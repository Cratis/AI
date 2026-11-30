# Select the JVM client from Java

## Standalone worker

Use Java 17 or later and resolve `io.cratis:chronicle` from Maven Central. It supplies its matching `chronicle-contracts` dependency; do not select a second contracts version. Specify `io.cratis:chronicle` in the build's dependency catalog and select the latest published artifact. Then declare it in the module that uses it; `libs.cratis.chronicle` is an alias your own catalog defines:

```groovy
dependencies {
    implementation libs.cratis.chronicle
}
```

In a Java worker with development options, select the blocking facade:

```java
import io.cratis.chronicle.ChronicleOptions;
import io.cratis.chronicle.java.BlockingChronicleClient;

class CheckChronicleClient {
    public static void main(String[] args) {
        try (var client = BlockingChronicleClient.connect(ChronicleOptions.development())) {
            System.out.println(client.getEventStores());
        }
    }
}
```

`development()` targets the local development kernel on port 35000 with TLS and development credentials. For a deployed service, pass `ChronicleOptions.fromConnectionString(...)` a connection string from its configuration. Listing a known store checks connectivity, not write access or observer delivery. Test the service's actual operation in a disposable namespace before deploying.

## Spring Boot host

Instead of the standalone dependency, select `io.cratis:chronicle-spring-boot-starter`. In an Arc Spring Boot application that integrates Chronicle with Arc commands, select `io.cratis:arc-chronicle-spring-boot-starter` instead; it includes the Chronicle starter. When the application is an event-sourced Arc application from the start, select `io.cratis:cratis` alone: one dependency for Arc, its Spring Boot wiring and that Chronicle integration (host setup is in `cratis-arc-host-application`). In every case the context owns and disposes the client. Inject the blocking `io.cratis.chronicle.spring.Chronicle` bean rather than calling `connect` again.

For example, configure the application's `application.properties` (names are illustrative):

```properties
cratis.chronicle.connection-string=${CHRONICLE_CONNECTION_STRING}
cratis.chronicle.event-store=Dispatch
```

Without overrides, the starter uses the development connection and store `Default`. By default it discovers artifacts under the application's base packages and waits for registration at startup. In a writer with a registered `ShipmentDispatched` event and an injected `Chronicle chronicle`, check the append separately:

```java
var result = chronicle.append(shipmentId, new ShipmentDispatched());
if (!result.isSuccess()) {
    throw new IllegalStateException("Append rejected: " + result);
}
```

## Specification module

`io.cratis:chronicle-testing` goes in the test configuration only (`testImplementation`), never in the service's runtime classpath; see `cratis-specifications-exercise-backend`.

## Wire inspection only

Choose `io.cratis:chronicle-contracts` alone for an offline protocol tool. For example, round-trip the payload of an ensure-store request without sending it (handle or declare `InvalidProtocolBufferException`):

```java
import Cratis.Chronicle.Contracts.EventStores.Eventstores.EnsureEventStoreRequest;

// Inside the inspection method:
var payload = EnsureEventStoreRequest.newBuilder().setName("Dispatch").build().toByteArray();
var decoded = EnsureEventStoreRequest.parseFrom(payload);
System.out.println(decoded.getName()); // Dispatch
```

## Not supported in this SDK

- The contracts-only artifact cannot provide the blocking application client or run an observer. Choose the client or the host starter for a worker.
- The JVM client does not run in a browser. When another service owns the operation, call that service's application endpoint (for example, submit a shipment dispatch command); do not expose kernel credentials or reconstruct the worker with stubs.
