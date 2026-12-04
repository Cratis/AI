# Build a Chronicle store to photograph

An empty store shows nothing and a real one is not publishable. Start a throwaway Chronicle from the development image, seed it with a tiny invented domain, and read the state back before any capture.

## Start a container the script owns

The development image bundles MongoDB and the browser Workbench, and serves both client connections and the Workbench over HTTPS on container port 35000. Give the container a unique name, publish only on loopback, and pick a host port nothing else is listening on.

```bash
name="shots-chronicle-$$"; port=35100
lsof -nP -iTCP:"$port" -sTCP:LISTEN && { echo "port $port is taken"; exit 1; }
docker run --pull=always -d --name "$name" --ulimit nofile=65536:65536 \
  -p 127.0.0.1:"$port":35000 cratis/chronicle:latest-development
docker inspect --format '{{.Image}}' "$name"
until [ "$(curl -sk -o /dev/null -w '%{http_code}' "https://localhost:$port/health")" = 200 ]; do sleep 2; done
```

- `docker inspect` prints the image ID the floating tag resolved to. Keep it with the shot definition; the tag alone does not identify what was photographed.
- `--ulimit nofile` raises the open-file limit the bundled MongoDB needs. Without it MongoDB can abort during index creation, and the reason appears only in `docker logs`.
- The image generates a self-signed certificate, which is why `curl` needs `-k` here. Skip certificate checks only for this loopback address.
- Add a timeout to the health loop in a kept script, and print `docker logs "$name"` when it expires.
- Tear down with `docker rm -f "$name"`: the variable, never a literal shared name.

## Seed a tiny domain

Write the seed as a small client program kept with the publishing project. Follow `cratis-chronicle-connect-application` and `cratis-chronicle-record-event` (both in `cratis/chronicle`) for the client code; this page covers only what makes a seed photogenic and repeatable.

- **Invented and recognizable.** A handful of event types and a few dozen events from an obviously fictional domain. Use reserved example domains for any email or web address, and no real person or organization.
- **Stable identifiers.** Use domain keys the seed chooses, such as a catalog number or a handle, as event source identifiers, so the same rows appear on every run. Generated identifiers and timestamps still change; never promise a byte-identical frame.
- **One store, one namespace** created for the shot, with names that read well in the frame.
- **A connected client when the shot shows observers.** Observers of a client that has exited can be reported as disconnected. Keep the seed program running while capturing when the frame should show active observers.
- **A real fault when the shot shows a failure.** Have one observer in the seed throw for one chosen event source, and enable that fault before the client connects, because Chronicle retries a failed partition by itself and the failure can clear before the capture. `cratis-chronicle-inspect-observer` (in `cratis/chronicle/client-dotnet`) describes the retry behavior.

## Read the state back from a clean shell

The CLI resolves its server from `--server`, then the `CHRONICLE_CONNECTION_STRING` environment variable, then the active context in the home directory, then a default local address. A capture shell that inherits a context or that variable can therefore read, or show, a real server. Run every read and every recording in an environment that has only what the shot needs:

```bash
shot() {
  env -i PATH="$PATH" TERM="${TERM:-xterm-256color}" HOME="${scratch:?}/home" \
    CRATIS_NO_UPDATE_CHECK=1 CHRONICLE_CONNECTION_STRING="${demo_server:?}" "$@"
}
mkdir -p "$scratch/home"
shot cratis chronicle event-stores list -o plain
shot cratis chronicle observers list -e "${demo_store:?}" -n "${demo_namespace:?}" -o plain
shot cratis chronicle failed-partitions list -e "$demo_store" -n "$demo_namespace" -o plain
shot cratis chronicle events tail -e "$demo_store" -n "$demo_namespace" -o plain
```

- `demo_server` is a `chronicle://` connection string for `localhost` and the chosen port. With an empty home there is no saved context, so the connection string has to carry the client credentials itself; a string without them is refused with an authentication error. On the development image, use the development client that Chronicle's connection-string documentation gives for local work. Keep the string in the environment, as above, so it never appears in a typed command or a frame.
- `env -i` also removes the variables by which the CLI detects a coding agent and switches to compact JSON.
- **Check the store name first.** A read against a store name that does not exist succeeds with an empty list, and can leave an empty store of that name on the server, which then appears in the Workbench store picker. Confirm the name with `event-stores list` before trusting an empty result; an empty list is not a healthy store.
- **Healthy take:** every seeded observer is listed in its expected state and the failed-partitions list is empty.
- **Faulted take:** the failed-partitions row names the expected observer and partition.
- Record the tail sequence number and the failed-partition rows before and after capturing. Equal values are the evidence that capturing changed nothing.

## Rejected append versus failed partition

A constraint violation is returned to the appender, and the rejected event is not stored. A failed partition is recorded when an observer fails while handling a stored event. Neither implies the other. Show a rejection only after the seed program observed one on this store, and keep it a separate shot. `cratis-chronicle-constrain-append` (in `cratis/chronicle`) owns how a constraint is declared.
