resource "auth0_action" "club_claims" {
  name    = "club-claims"
  runtime = "node22"
  deploy  = true
  code    = file("${path.module}/actions/club-claims.js")

  supported_triggers {
    id      = "post-login"
    version = "v3"
  }
}

resource "auth0_trigger_actions" "post_login" {
  trigger = "post-login"

  actions {
    id           = auth0_action.club_claims.id
    display_name = auth0_action.club_claims.name
  }
}
