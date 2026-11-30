# Select the Chronicle dependency for Kotlin

## Standalone JVM service or worker

Use a Kotlin/JVM module with JDK 17 or later and Maven Central. Declare `io.cratis:chronicle` in the module that owns the event-store operation. With a Gradle version catalog, define `libs.cratis.chronicle` for that coordinate and use `implementation(libs.cratis.chronicle)`. The client supplies its matching `io.cratis:chronicle-contracts` dependency; do not select a separate contracts version.

Compile the module to verify selection. For a live read-only smoke check, ask the kernel for its store names from a coroutine:

```kotlin
import io.cratis.chronicle.ChronicleClient
import io.cratis.chronicle.ChronicleOptions

suspend fun storeNames(connectionString: String): List<String> =
    ChronicleClient(ChronicleOptions.fromConnectionString(connectionString)).use { client ->
        client.getEventStores()
    }
```

Construction starts the connection; `use` closes this short-lived probe. In a worker, reuse the client until shutdown. A returned list (even empty) verifies the read, not write access or observer delivery. In a disposable namespace on the intended kernel, verify the worker's actual append result or delivery before rollout. If client imports do not resolve, check that the application artifact, not just contracts, is on the compile classpath.

## Existing Spring Boot host

Choose `io.cratis:chronicle-spring-boot-starter` instead. It brings the application client and auto-configures the client and event-store beans. Configure the store with `cratis.chronicle.event-store=Dispatch` (names are illustrative); set `cratis.chronicle.connection-string` for a non-development kernel. Otherwise the starter targets the local development kernel and uses the `Default` store and namespace unless configured.

```kotlin
import io.cratis.chronicle.IEventStore
import org.springframework.stereotype.Service

@Service
class DispatchWorker(private val eventStore: IEventStore)
```

In an Arc Spring Boot application whose commands use Chronicle, choose `io.cratis:arc-chronicle-spring-boot-starter` instead; it brings the Chronicle starter, so do not declare both. When the application is an event-sourced Arc application from the start, declare `io.cratis:cratis` alone: one dependency for Arc, its Spring Boot wiring and that Chronicle integration. Host setup is in `cratis-arc-host-application`.

Successful injection checks registration, not kernel acceptance. Let the host dispose of its client. If the bean is absent, check that the starter is installed and Spring Boot auto-configuration is enabled rather than constructing another client.

## Specification module

`io.cratis:chronicle-testing` goes in the test configuration only (`testImplementation`), never in the service's runtime classpath; see `cratis-specifications-exercise-backend`.

## Protocol tool only

Declare `io.cratis:chronicle-contracts` alone for a JVM tool that encodes or inspects protocol messages. For example, round-trip a request without opening a connection:

```kotlin
import Cratis.Chronicle.Contracts.EventStores.Eventstores.EnsureEventStoreRequest

fun checkWireShape() {
    val request = EnsureEventStoreRequest.newBuilder().setName("Dispatch").build()
    check(EnsureEventStoreRequest.parseFrom(request.toByteArray()).name == "Dispatch")
}
```

This does not create a store. If the tool must operate on stores rather than messages, choose the application client.

## Not supported in this SDK

- Running the JVM client in Kotlin/JS or Kotlin/Native — call the owning service's application endpoint instead. Also use that boundary for a JVM caller that does not own the operation: for example, submit a dispatch command to the dispatch service rather than appending its event directly.
