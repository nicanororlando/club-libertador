# Stack Profile: `java-remote`

| Field | Value |
|---|---|
| Id | `java-remote` |
| Version | 1.0.0 |
| Kind | bff |
| Summary | Reactive Java 21 Spring Boot WebFlux remote / Backend-for-Frontend: authenticates, orchestrates, and maps calls to downstream services; owns no database |
| Fits | Microservices (BFF/remote role, see `.github/playbooks/architecture/microservices.md`); an authenticated edge in front of a modular monolith |
| Detect (existing code) | `build.gradle` with `spring-boot-starter-webflux`; `RouterFunction` beans |

## Placeholders

| Placeholder | Meaning | Example |
|---|---|---|
| `<component>` | Component name | `orders-remote` |
| `<component-path>` | Folder (never the repo root) | `apps/orders-remote` |
| `<service-name>` | Service name used in docs and config | `orders-remote` |
| `com.example.<service>` | Base package (dotted) | `com.acme.ordersremote` |
| `com/example/<service>` | Base package as a path (the dotted value with `.` replaced by `/`) | `com/acme/ordersremote` |
| `<port>` | Local HTTP port | `8080` |
| `<frontend>` | Calling frontend(s) | `web` |
| `<downstream-services>` | Services it calls | `orders-svc`, `customers-svc` |

**Optional sections:** delete the Redis/caching rows and rules if nothing is cached, and the internal/external consumer split if there's only one consumer.

## Files

| Source (`instructions/`) | `applyTo` | Purpose |
|---|---|---|
| `overview.instructions.md` | `<component-path>/**` | Stack, commands, layout, request flow, patterns, "don't use", spec & task requirements |
| `critical-rules.instructions.md` | `<component-path>/**` | Reactive, security, dates, resilience, logging, secrets, caching |
| `api-standards.instructions.md` | `<component-path>/**/*.java` | How the remote implements `.github/playbooks/architecture/api-conventions.md` |
| `testing.instructions.md` | `<component-path>/src/test/**` | Router/handler, service, client, and security tests |
| `definition-of-done.instructions.md` | `<component-path>/**` | Validation gate and checklist |

## Validation gate

```bash
./gradlew build && ./gradlew checkstyleMain pmdMain spotbugsMain
```

## Skeleton (first spec for this component)

1. Generate the project with Spring Initializr (Gradle, Java 21, the current Spring Boot 3.x): `webflux`, `oauth2-resource-server`, `actuator`, `validation`, `lombok`, `cache`. Add `springdoc-openapi-starter-webflux-ui`, `resilience4j-reactor` + `resilience4j-spring-boot3`, MapStruct, and the test libraries (`reactor-test`, `spring-security-test`, `mockwebserver`)
2. Add Checkstyle, PMD, SpotBugs, and JaCoCo to `build.gradle` (`jacocoTestReport` with XML output; `jacocoTestCoverageVerification` with an 80% line floor, wired into `check`); add OpenTelemetry via Micrometer Observation + the OTel bridge and OTLP exporter, with `service.name`, `service.version` (commit SHA), and `deployment.environment` (`.github/playbooks/observability.md`)
3. Create the layout: `config/`, `security/`, `routes/`, `common/` (`ApiResponse`, `ApiErrors`, paging), and one example feature package
4. Configure `SecurityWebFilterChain` (authenticated by default; only `/api/health` and the probes allowed), a `HealthRouter` serving `GET /api/health` → `{ status, version }`, where `version` is the commit SHA written into build info (`springBoot { buildInfo { properties { additional = [commit: System.getenv('GITHUB_SHA') ?: 'local'] } } }`, read via `BuildProperties.get("commit")`) and covered by a contract test (actuator stays on the internal management port), the `IdentityService`, one `WebClient` bean with timeouts and a circuit breaker, and `application.yml` with `application-local.yml` git-ignored
5. Add one route with router, handler, service, and client tests, plus `401`/`403` security tests
6. Copy `ci.yml` to `.github/workflows/<component>-ci.yml`, fill its placeholders, and add the shared paths it depends on (`packages/...`, root config) to its `PATHS` pattern
7. Run the validation gate and record the measured durations in the overview's **Build & Validation** section

## Common issues

| Symptom | Cause | Fix |
|---|---|---|
| Dependencies look stale | Gradle cache | `./gradlew --refresh-dependencies clean build` |
| `./gradlew` permission denied (Linux/macOS/CI) | The wrapper lost its executable bit | `git update-index --chmod=+x gradlew` and commit |
