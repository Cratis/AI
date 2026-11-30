# Type discovery in Java

Not supported in this SDK: the Cratis type universe, implementation sets and naming-convention binding. In a Spring Boot host, use Spring's component scanning instead. Without Spring, pass the list to the consumer's constructor yourself.

Names in the example are illustrative.

```java
public interface ExportFormat {
    boolean canHandle(String mediaType);
    String render(Summary summary);
}

@Component
public class CsvExportFormat implements ExportFormat { /* ... */ }

@Component
public class Exporter {
    private final List<ExportFormat> formats;

    public Exporter(List<ExportFormat> formats) {
        this.formats = formats;
    }

    public String export(Summary summary, String mediaType) {
        var matches = formats.stream().filter(format -> format.canHandle(mediaType)).toList();
        if (matches.isEmpty()) {
            throw new UnsupportedMediaType(mediaType);
        }
        if (matches.size() > 1) {
            throw new AmbiguousExportFormat(mediaType);
        }
        return matches.get(0).render(summary);
    }
}
```

- Annotate each implementation with `@Component` inside a scanned package. Spring injects every bean of the contract into the `List`.
- Spring beans are singletons by default, unlike the transient default in C#. Use `@Scope` when an implementation must not be shared.
- Do not rely on list order unless the implementations declare `@Order`.
