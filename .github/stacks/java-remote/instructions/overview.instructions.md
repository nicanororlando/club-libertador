---
applyTo: "<component-path>/**"
---

# <component> — Stack Overview (`java-remote`)

Trust these instructions. Search the codebase only when something here is missing, fails, or no longer matches the code.

## What This Component Is

`<service-name>` is a **reactive Spring Boot WebFlux remote (Backend-for-Frontend)**. It sits between `<frontend>` and `<downstream-services>` and is responsible for:

- **Authentication and authorization** of every request (OAuth2/JWT resource server)
- **Orchestration and aggregation**: calling one or more downstream services, in parallel where possible, and combining the results
- **Mapping** downstream models to the contract the frontend needs
- **Resilience**: timeouts, circuit breakers, and bounded retries around every downstream call
- **Caching** of shared, non-user-specific reference data
- Exposing a documented REST API (OpenAPI)

It **does not own a database**. Persistence and business rules on stored data belong to the downstream services. If a change needs a new collection, table, or stored field, it belongs in a downstream service, not here.

**Consumers** (delete if there's only one): `external` (end users of `<frontend>`) and `internal` (support or back-office tools), each with its own security rules.

## Tech Stack

| Area | Choice |
|---|---|
| Language | Java 21 (Gradle toolchain) |
| Framework | Spring Boot 3.x **WebFlux** on Netty; functional routing (`RouterFunction`), never `@RestController` |
| Reactive | Project Reactor (`Mono` / `Flux`) end to end |
| Security | Spring Security OAuth2 Resource Server (JWT), `SecurityWebFilterChain` |
| HTTP client | `WebClient` built from the injected `WebClient.Builder`, one bean per downstream service |
| Resilience | Resilience4j (`resilience4j-reactor`): circuit breaker per downstream, plus response timeouts |
| Caching | Spring Cache with Redis (Lettuce) or Caffeine, reference data only |
| API docs | springdoc-openapi WebFlux UI, documented inline with `SpringdocRouteBuilder` |
| Validation | Jakarta Bean Validation, invoked explicitly in handlers |
| Logging | SLF4J (with the Spring Boot default backend), structured `key={}` messages |
| Code generation | Lombok, MapStruct |
| Tests | JUnit 5, Mockito, Reactor Test (`StepVerifier`), `WebTestClient`, spring-security-test, OkHttp `MockWebServer` |
| Quality | Checkstyle, PMD, SpotBugs, JaCoCo |
| Build | Gradle wrapper (`./gradlew`); no Maven, no global Gradle |

Always check `build.gradle` (and any version catalog or `gradle/*.gradle`) for exact versions before using a library API.

## Build & Validation

Run from `<component-path>`.

```bash
./gradlew build                               # compile + tests + static analysis
./gradlew test                                # unit tests only
./gradlew bootRun                             # run locally on <port>
./gradlew checkstyleMain pmdMain spotbugsMain # static analysis, must be clean for touched code
./gradlew jacocoTestReport                    # coverage report in build/reports/jacoco/
./gradlew --refresh-dependencies clean build  # full clean build when dependencies look stale
```

**Local endpoints:** `http://localhost:<port>/api/health` (public `{ status, version }`) · `http://localhost:<port>/swagger-ui.html` · actuator on the internal management port

**Local configuration:** `src/main/resources/application.yml` plus `application-local.yml` (git-ignored). Secrets come from environment variables, never from committed files.

## Project Layout

```
src/main/java/com/example/<service>/
├── Application.java
├── config/            WebClient beans (one per downstream), security, cache, OpenAPI, @ConfigurationProperties
├── security/          JWT → identity conversion, IdentityService, authorization helpers
├── routes/            RouterFunction beans, one *Router per feature
├── common/            Response envelope, ApiError, paging, logging helpers, shared constants
└── {feature}/         One package per feature (vertical slice)
    ├── handler/       *Handler: identity, validation, status mapping
    ├── service/       *Service: orchestration, aggregation, mapping
    ├── client/        *Client: one downstream service, WebClient + circuit breaker
    ├── model/         Request/response DTOs and downstream models
    └── mapper/        MapStruct mappers (when mapping is non-trivial)
src/main/resources/    application*.yml
src/test/java/...      Mirrors main; one test class per production class
```

New feature code goes in its feature package. Only truly shared infrastructure goes in `config/`, `security/`, or `common/`.

## Request Flow

```
Router  (routes/*Router — path, accept, OpenAPI metadata)
  → Handler  ({feature}/handler — resolve identity, validate input, map result/errors to ServerResponse)
    → Service  ({feature}/service — authorization on data, orchestration, Mono.zip for parallel calls, mapping)
      → Client  ({feature}/client — WebClient + timeout + circuit breaker, maps downstream errors)
        → Downstream service
```

**Status mapping:** invalid input → `400`; no or invalid token → `401` (Spring Security); authenticated but not allowed → `403`; empty result → `404`; a meaningful downstream `4xx` (such as `404` or `409`) is propagated as-is; downstream unavailable, timed out, or circuit open → `503`; anything unexpected → `500`. Every error body uses the envelope in `.github/playbooks/architecture/api-conventions.md`, with a generic description.

## Core Patterns

### Router

```java
@Configuration
public class OrdersRouter {

    @Bean
    public RouterFunction<ServerResponse> ordersRoutes(OrdersHandler handler) {
        return SpringdocRouteBuilder.route()
            .GET("/api/v1/orders/{orderId}", accept(MediaType.APPLICATION_JSON), handler::getById,
                ops -> ops.tag("orders").operationId("getOrderById")
                    .description("Returns one order owned by the caller")
                    .parameter(parameterBuilder().name("orderId").in(ParameterIn.PATH))
                    .response(responseBuilder().responseCode("200").implementation(OrderResponse.class))
                    .response(responseBuilder().responseCode("404"))
                    .response(responseBuilder().responseCode("503")))
            .build();
    }
}
```

### Handler

```java
@Component
@RequiredArgsConstructor
public class OrdersHandler {

    private static final Logger LOG = LoggerFactory.getLogger(OrdersHandler.class);

    private final IdentityService identityService;
    private final OrdersService ordersService;

    public Mono<ServerResponse> getById(ServerRequest request) {
        String orderId = request.pathVariable("orderId");
        return identityService.currentUser()
            .flatMap(user -> ordersService.getOrder(user, orderId))
            .flatMap(order -> ServerResponse.ok().bodyValue(ApiResponse.of(order)))
            .switchIfEmpty(ApiErrors.notFound("order_not_found", "Order not found"))
            .onErrorResume(AccessDeniedException.class, e -> ApiErrors.forbidden())
            .onErrorResume(DownstreamClientException.class, e -> ApiErrors.fromDownstream(e)) // meaningful 4xx (409, ...) propagated
            .onErrorResume(DownstreamUnavailableException.class, e -> {
                LOG.warn("Orders downstream unavailable, orderId={}", orderId, e);
                return ApiErrors.serviceUnavailable();
            })
            .onErrorResume(e -> !(e instanceof ResponseStatusException), e -> {
                LOG.error("Unexpected error loading order, orderId={}", orderId, e);
                return ApiErrors.internal(); // generic description, never e.getMessage()
            });
    }
}
```

### Downstream client

```java
@Component
public class OrdersClient {

    private final WebClient webClient;
    private final CircuitBreaker circuitBreaker;

    public OrdersClient(@Qualifier("ordersWebClient") WebClient webClient, CircuitBreakerRegistry registry) {
        this.webClient = webClient;
        this.circuitBreaker = registry.circuitBreaker("orders");
    }

    private static final ParameterizedTypeReference<ApiResponse<OrderDto>> ORDER = new ParameterizedTypeReference<>() {};

    public Mono<OrderDto> getOrder(String orderId) {
        return webClient.get().uri("/api/v1/orders/{id}", orderId)
            .exchangeToMono(response -> {
                HttpStatusCode status = response.statusCode();
                if (status.is2xxSuccessful()) return response.bodyToMono(ORDER).map(ApiResponse::content); // unwrap the envelope
                if (status.value() == 404) return response.releaseBody().then(Mono.empty());                // genuinely empty
                if (status.is4xxClientError()) return response.bodyToMono(ApiErrorResponse.class)
                    .flatMap(body -> Mono.error(new DownstreamClientException("orders", status, body)));
                return response.releaseBody().then(Mono.error(new DownstreamUnavailableException("orders", status)));
            })
            .timeout(Duration.ofSeconds(3))
            .transformDeferred(CircuitBreakerOperator.of(circuitBreaker))
            .onErrorMap(TimeoutException.class, e -> new DownstreamUnavailableException("orders", e))
            .onErrorMap(CallNotPermittedException.class, e -> new DownstreamUnavailableException("orders", e));
    }
}
```

The `WebClient` bean is built in `config/` from the injected `WebClient.Builder` (so tracing, metrics, and codecs apply), with a base URL from `@ConfigurationProperties` and a Reactor Netty `responseTimeout`.

## What NOT to Use

| Don't use | Use instead |
|---|---|
| `@RestController`, `@GetMapping`, Spring MVC | `RouterFunction` beans with `SpringdocRouteBuilder` |
| `RestTemplate`, `new WebClient` per call | An injected, configured `WebClient` bean per downstream |
| `.block()`, `.toFuture().get()`, `Thread.sleep` | `flatMap`, `zip`, `switchIfEmpty`, `onErrorResume`, `delayElement` |
| `.subscribe()` inside a handler or service | Return the publisher and let WebFlux subscribe |
| `LocalDateTime`, `java.util.Date` for timestamps | `Instant` / `OffsetDateTime` in UTC |
| `@Operation`/`@ApiResponse` annotations on handlers | Inline OpenAPI metadata in the router |
| A database, ORM, or message broker | A downstream service that owns the data |
| Maven, a global Gradle install | `./gradlew` |
| `System.out`, `printStackTrace()`, string-concatenated logs | SLF4J with `{}` placeholders |

## Spec & Task Requirements

When a spec touches this component:

- **New or changed routes:** write `sub-specs/api-spec.md` following `.github/playbooks/architecture/api-conventions.md`: route, verb, identity and authorization rule (scopes **and** resource-level check), parameters with limits, the response envelope, and **every** status code, with the downstream call(s) behind it
- **Tests per route:** router/handler tests (success, `400`, `401`, `403`, `404`, `503`, `500`), service tests with `StepVerifier`, client tests against `MockWebServer` (`5xx`, timeout, malformed body, open circuit), and a test proving forbidden cases never call downstream
- **New downstream:** a `WebClient` bean, timeouts, a circuit breaker, error mapping, and configuration properties; the downstream and its contract are recorded in `.agent-os/product/architecture.md`
- **Persistence requests:** push back. Data belongs to a downstream service (see `.github/playbooks/architecture/microservices.md`)
- **Cross-environment:** new or changed routes get `automation` API specs (`api/`: `@regression`, `@smoke` for the critical path, and `401`/`403` checks)
- **Expected deliverables** are verifiable with sample requests (`curl` or Swagger UI) and the test suite

## Agent Behavior: Be Critical, Not Compliant

- Push back when a request would break a rule here or in the instruction files (blocking calls, `@RestController`, `RestTemplate`, `LocalDateTime`, a route without identity resolution, an unprotected route, a downstream call without timeout and circuit breaker, persistence added to the remote). Explain why and propose the compliant alternative. The developer has the final say once the tradeoff is clear.
- Prefer the existing pattern in the same feature package over a new approach.
- Proactively flag missing tests, missing error paths, and authorization gaps.
