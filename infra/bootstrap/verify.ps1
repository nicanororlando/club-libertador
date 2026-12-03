#Requires -Version 7
<#
.SYNOPSIS
  Verifies the one-time bootstrap (infra-foundation task 1, delivery-pipeline task 1.4 "--check").

.DESCRIPTION
  Read-only checks, run by the owner after `terraform -chdir=infra/bootstrap apply` with their own sessions:
  `az login`, `gh auth login`, `terraform login` (HCP Terraform). Exits 1 when any check fails.

  - Azure: resource groups, role assignments scoped to their own resource group (apply identities: Contributor and
    Key Vault Secrets Officer; club-api identity: Key Vault Secrets User), and nothing at subscription scope.
  - Entra: federated credentials with the expected GitHub subjects (one per environment, none for pull requests).
  - HCP Terraform: workspaces n2a and prod exist with execution mode "local".
  - GitHub: environments, prod reviewers and main-only policies, branch protection with the required checks,
    the repository/environment variables by name, and the infrastructure credentials as secrets of the n2a and prod
    environments, never of the repository.

.EXAMPLE
  pwsh infra/bootstrap/verify.ps1
#>
[CmdletBinding()]
param(
    [string] $Repository = 'nicanororlando/club-libertador',
    [string] $HcpOrganization = 'clublibertador'
)

$ErrorActionPreference = 'Stop'
$failures = [System.Collections.Generic.List[string]]::new()

function Assert-That([bool] $Condition, [string] $Message) {
    if ($Condition) { Write-Host "  ok   $Message" -ForegroundColor Green }
    else { Write-Host "  FAIL $Message" -ForegroundColor Red; $failures.Add($Message) }
}

$bootstrap = Join-Path $PSScriptRoot '.'
$outputs = terraform "-chdir=$bootstrap" output -json | ConvertFrom-Json
$environments = @('n2a', 'prod')
$subscription = $outputs.azure_subscription_id.value

Write-Host 'Azure role assignments'
foreach ($env in $environments) {
    $rg = $outputs.resource_groups.value.$env
    $rgScope = "/subscriptions/$subscription/resourceGroups/$rg"
    Assert-That ([bool](az group show --name $rg --query id -o tsv 2>$null)) "resource group $rg exists"

    $apply = $outputs.apply_client_ids.value.$env
    $roles = az role assignment list --assignee $apply --all --query '[].{role:roleDefinitionName,scope:scope}' -o json | ConvertFrom-Json
    Assert-That (($roles | Where-Object { $_.scope -ne $rgScope }).Count -eq 0) "apply identity ($env) has no assignment outside $rg"
    foreach ($role in 'Contributor', 'Key Vault Secrets Officer') {
        Assert-That ([bool]($roles | Where-Object { $_.role -eq $role })) "apply identity ($env) has $role on $rg"
    }

    $identity = $outputs.club_api_identities.value.$env
    $principal = az identity show --name $identity --resource-group $rg --query principalId -o tsv
    $appRoles = az role assignment list --assignee $principal --all --query '[].roleDefinitionName' -o json | ConvertFrom-Json
    Assert-That (($appRoles.Count -eq 1) -and ($appRoles[0] -eq 'Key Vault Secrets User')) "club-api identity ($env) only reads Key Vault secrets"
}

Write-Host 'Federated credentials'
$expected = @{}
foreach ($env in $environments) { $expected[$outputs.apply_client_ids.value.$env] = "repo:${Repository}:environment:$env" }
foreach ($clientId in $expected.Keys) {
    $subjects = az ad app federated-credential list --id $clientId --query '[].subject' -o json | ConvertFrom-Json
    Assert-That (($subjects.Count -eq 1) -and ($subjects[0] -eq $expected[$clientId])) "federated subject $($expected[$clientId])"
}

Write-Host 'HCP Terraform workspaces'
$credentials = Get-Content (Join-Path $HOME '.terraform.d/credentials.tfrc.json') | ConvertFrom-Json
$headers = @{ Authorization = "Bearer $($credentials.credentials.'app.terraform.io'.token)" }
foreach ($env in $environments) {
    $ws = Invoke-RestMethod -Headers $headers "https://app.terraform.io/api/v2/organizations/$HcpOrganization/workspaces/$env"
    Assert-That ($ws.data.attributes.'execution-mode' -eq 'local') "workspace $env uses local execution"
}

Write-Host 'GitHub settings'
$ghEnvironments = (gh api "repos/$Repository/environments" | ConvertFrom-Json).environments
foreach ($name in 'n2a', 'prod', 'automation-n2a', 'automation-prod') {
    Assert-That ([bool]($ghEnvironments | Where-Object { $_.name -eq $name })) "environment $name exists"
}
$prod = $ghEnvironments | Where-Object { $_.name -eq 'prod' }
Assert-That ([bool]($prod.protection_rules | Where-Object { $_.type -eq 'required_reviewers' })) 'prod requires a reviewer'
Assert-That ($prod.deployment_branch_policy.protected_branches -eq $true) 'prod deploys only from main'

$protection = gh api "repos/$Repository/branches/main/protection" | ConvertFrom-Json
Assert-That ($protection.allow_force_pushes.enabled -eq $false) 'main rejects force pushes'
foreach ($check in 'web gate', 'club-api gate', 'automation gate', 'infra gate', 'security / secrets (gitleaks)') {
    Assert-That ($protection.required_status_checks.contexts -contains $check) "main requires '$check'"
}

$repositoryVariables = (gh api "repos/$Repository/actions/variables" | ConvertFrom-Json).variables
$variables = $repositoryVariables.name
foreach ($name in 'AZURE_TENANT_ID', 'AZURE_SUBSCRIPTION_ID', 'CLOUDFLARE_ACCOUNT_ID', 'ATLAS_ORG_ID', 'CODEQL_ENABLED', 'GHAS_ENABLED') {
    Assert-That ($variables -contains $name) "repository variable $name"
}
# The SAST and dependency-review jobs that run (security.yml) are the ones main requires; a skipped job counts as passing.
$codeql = ($repositoryVariables | Where-Object { $_.name -eq 'CODEQL_ENABLED' }).value -eq 'true'
$ghas = ($repositoryVariables | Where-Object { $_.name -eq 'GHAS_ENABLED' }).value -eq 'true'
$sastChecks = $codeql ? @('security / sast (codeql csharp)', 'security / sast (codeql javascript-typescript)') : @('security / sast (semgrep)')
foreach ($check in $sastChecks + ($ghas ? @('security / dependency review') : @())) {
    Assert-That ($protection.required_status_checks.contexts -contains $check) "main requires '$check'"
}

# Infrastructure credentials live in the n2a and prod environments (one set each). A repository secret is readable
# by every workflow on every branch, outside the prod reviewer and main-only rule.
$infraSecrets = 'TF_API_TOKEN', 'CLOUDFLARE_API_TOKEN', 'MONGODB_ATLAS_PUBLIC_KEY', 'MONGODB_ATLAS_PRIVATE_KEY', 'GRAFANA_CLOUD_TOKEN'
$secrets = (gh api "repos/$Repository/actions/secrets" | ConvertFrom-Json).secrets.name
foreach ($name in $infraSecrets + 'AUTH0_TF_CLIENT_ID', 'AUTH0_TF_CLIENT_SECRET', 'AUTH0_PLAN_CLIENT_ID', 'AUTH0_PLAN_CLIENT_SECRET') {
    Assert-That ($secrets -notcontains $name) "$name is not a repository secret"
}
foreach ($env in $environments) {
    $envVariables = (gh api "repos/$Repository/environments/$env/variables" | ConvertFrom-Json).variables.name
    Assert-That ($envVariables -contains 'AZURE_CLIENT_ID') "environment $env has AZURE_CLIENT_ID"
    $envSecrets = (gh api "repos/$Repository/environments/$env/secrets" | ConvertFrom-Json).secrets.name
    foreach ($name in $infraSecrets) {
        Assert-That ($envSecrets -contains $name) "environment $env has the secret $name (set by the owner)"
    }
}

if ($failures.Count -gt 0) {
    Write-Host "`n$($failures.Count) check(s) failed." -ForegroundColor Red
    exit 1
}
Write-Host "`nBootstrap verified." -ForegroundColor Green
