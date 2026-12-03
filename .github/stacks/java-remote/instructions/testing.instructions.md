---
applyTo: "<component-path>/src/test/**"
---

# Instructions - Testing (Java Remote)

## 🎯 What Every Change Needs

| Change | Required tests |
|---|---|
| New or changed route | Router/handler test over HTTP: success, `400`, `401`, `403`, `404`, `503`, `500` |
| Service logic | Service test with `StepVerifier`: each branch, empty results, each error mapping, parallel-call combinations |
| Downstream client | Client test against `MockWebServer`: `200`, `404`, `4xx`, `5xx`, timeout, malformed body, circuit-breaker open |
| Authorization rule | A test that the forbidden case returns `403` **and never calls downstream** |
| Mapper | A test for every non-trivial mapping, including nulls and missing optional fields |

Don't reduce coverage on changed code. Never call a real downstream service from a test.

## 🧪 Router + Handler Tests

Bind `WebTestClient` to the router, mock the service, and simulate the caller with spring-security-test.

```java
class OrdersHandlerTest {

    private final OrdersService ordersService = mock(OrdersService.class);
    private final IdentityService identityService = mock(IdentityService.class);
    private WebTestClient client;

    @BeforeEach
    void setUp() {
        var handler = new OrdersHandler(identityService, ordersService);
        client = WebTestClient.bindToRouterFunction(new OrdersRouter().ordersRoutes(handler)).build();
        when(identityService.currentUser()).thenReturn(Mono.just(TestUsers.customer("u-1")));
    }

    @Test
    void getById_returnsOrder() {
        when(ordersService.getOrder(any(), eq("o-1"))).thenReturn(Mono.just(TestOrders.order("o-1")));

        client.get().uri("/api/v1/orders/o-1").exchange()
            .expectStatus().isOk()
            .expectBody().jsonPath("$.content.id").isEqualTo("o-1");
    }

    @Test
    void getById_downstreamUnavailable_returns503WithGenericError() {
        when(ordersService.getOrder(any(), eq("o-1")))
            .thenReturn(Mono.error(new DownstreamUnavailableException("orders", new RuntimeException("boom"))));

        client.get().uri("/api/v1/orders/o-1").exchange()
            .expectStatus().isEqualTo(503)
            .expectBody()
            .jsonPath("$.errors[0].code").isEqualTo("service_unavailable")
            .jsonPath("$.errors[0].description").value(d -> assertThat((String) d).doesNotContain("boom"));
    }
}
```

**Security tests** use the real `SecurityWebFilterChain` (for example `@WebFluxTest` with the security config imported) and `SecurityMockServerConfigurers.mockJwt()`:

```java
client.get().uri("/api/v1/orders/o-1").exchange().expectStatus().isUnauthorized();

client.mutateWith(mockJwt().authorities(new SimpleGrantedAuthority("SCOPE_orders:read")))
    .get().uri("/api/v1/orders/o-1").exchange().expectStatus().isOk();
```

## 🔁 Service Tests

```java
StepVerifier.create(service.getOrderSummary(user, "o-1"))
    .assertNext(summary -> assertThat(summary.items()).hasSize(2))
    .verifyComplete();

StepVerifier.create(service.getOrder(otherUser, "o-1"))
    .expectError(AccessDeniedException.class)
    .verify();
verifyNoInteractions(ordersClient); // forbidden → downstream never called
```

- Use `StepVerifier.withVirtualTime(...)` for timeouts, retries, and delays; never sleep
- Use a fixed `Clock` for anything time-dependent

## 🌐 Client Tests

Use OkHttp `MockWebServer` (or WireMock) with a real `WebClient` pointed at it, so status handling, timeouts, and deserialization are tested for real:

```java
server.enqueue(new MockResponse().setResponseCode(503));
StepVerifier.create(client.getOrder("o-1"))
    .expectError(DownstreamUnavailableException.class)
    .verify();

RecordedRequest request = server.takeRequest();
assertThat(request.getPath()).isEqualTo("/orders/o-1");
```

Also assert the outbound request: method, path, query, propagated correlation id, and the right token type. Never assert on a real secret.

## ✍️ Conventions

- Test classes mirror the production package; one test class per production class
- Name tests `method_condition_expectedResult`
- Build test data with small factories (`TestUsers`, `TestOrders`) instead of copying JSON across tests
- No real network, no real clocks, no `Thread.sleep`, no ordering dependencies between tests
- Run `./gradlew test` for the touched module, then `./gradlew build` before committing
