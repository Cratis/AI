# Build a Chronicle store to photograph

An empty store shows nothing and a real one is not publishable. Start a throwaway Chronicle from the development image, seed it with a tiny invented domain, and read the state back before any capture.

## Start a container the script owns

The development image bundles MongoDB and the browser Workbench, and serves both client connections and the Workbench over HTTPS on container port 35000. Let Docker choose a free loopback port, and address the container only by the ID that `docker run` returned: a name or a fixed port can belong to someone else's container.

```bash
set -euo pipefail
[ -z "${DOCKER_HOST:-}" ] || { echo "DOCKER_HOST is set: not the local daemon" >&2; exit 1; }
case "$(docker context inspect --format '{{.Endpoints.docker.Host}}')" in
  unix://*) ;;
  *) echo "the Docker context is not a local socket" >&2; exit 1 ;;
esac
cid="$(docker run --pull=always -d --ulimit nofile=65536:65536 \
  -p 127.0.0.1::35000 cratis/chronicle:latest-development)"
trap 'docker rm -f "$cid" >/dev/null' EXIT
port="$(docker port "$cid" 35000/tcp | sed 's/.*://')"
[ -n "$port" ] || { echo "the container published no port" >&2; exit 1; }
docker inspect --format '{{.Image}}' "$cid"
for attempt in $(seq 1 60); do
  [ "$(docker inspect --format '{{.State.Running}}' "$cid")" = true ] || { docker logs "$cid" >&2; exit 1; }
  [ "$(curl -sk -o /dev/null -w '%{http_code}' "https://localhost:$port/health")" = 200 ] && break
  [ "$attempt" -lt 60 ] || { docker logs "$cid" >&2; exit 1; }
  sleep 2
done
```

- **Fail closed.** `set -e` stops the script when `docker run` fails, so nothing later probes a port or seeds a server the script did not start. Seed and capture in this same script, or pass `cid` and `port` on explicitly; never rediscover the container by name or image.
- **Local daemon only.** The two checks at the top refuse a remote or redirected Docker daemon, where "loopback" would be another machine. A local daemon that listens on something other than a Unix socket needs its own check.
- **The port is the container's.** `-p 127.0.0.1::35000` has Docker pick a free host port on loopback, and `docker port "$cid"` reads back the one bound to this container. Use only that port, and keep checking that this container is still running while waiting for health, so a healthy answer cannot come from a different server.
- **Clean up by ID.** The `trap` removes this container when the script exits, including on failure. Never remove a container by name or pattern.
- `docker inspect` prints the image ID the floating tag resolved to. Keep it with the shot definition; the tag alone does not identify what was photographed.
- `--ulimit nofile` raises the open-file limit the bundled MongoDB needs. Without it MongoDB can abort during index creation, and the reason appears only in `docker logs`.
- The image generates a self-signed certificate, which is why `curl` needs `-k` here. Skip certificate checks only for this loopback port.

## Seed a tiny domain

Write the seed as a small client program kept with the publishing project. Follow `cratis-chronicle-connect-application` and `cratis-chronicle-record-event` (both in `cratis/chronicle`) for the client code; this page covers only what makes a seed photogenic and repeatable.

- **Invented and recognizable.** A handful of event types and a few dozen events from an obviously fictional domain. Use reserved example domains for any email or web address, and no real person or organization.
- **Stable identifiers.** Use domain keys the seed chooses, such as a catalog number or a handle, as event source identifiers, so the same rows appear on every run. Generated identifiers and timestamps still change; never promise a byte-identical frame.
- **One store, one namespace** created for the shot, with names that read well in the frame.
- **A connected client when the shot shows observers.** Observers of a client that has exited can be reported as disconnected. Keep the seed program running while capturing when the frame should show active observers.
- **A real fault when the shot shows a failure.** Have one observer in the seed throw for one chosen event source, and enable that fault before the client connects, because Chronicle retries a failed partition by itself and the failure can clear before the capture. `cratis-chronicle-inspect-observer` (in `cratis/chronicle/client-dotnet`) describes the retry behavior.

## Read the state back from a clean shell

The CLI resolves its server from `--server`, then the `CHRONICLE_CONNECTION_STRING` environment variable, then the active context in the home directory, then a default local address. A capture shell that inherits a context or that variable can therefore read, or show, a real server. Run every read and every recording in an environment that has only what the shot needs. This wrapper is for a macOS or Linux shell; see the Windows note in [terminal clips](terminal-clips.md).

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

- `demo_server` is a `chronicle://` connection string for `localhost` and the port read back from the container. With an empty home there is no saved context, so the connection string has to carry the client credentials itself; a string without them is refused with an authentication error. On the development image, use the development client that Chronicle's connection-string documentation gives for local work. Keep the string in the environment, as above, so it never appears in a typed command or a frame.
- `env -i` also removes the variables by which the CLI detects a coding agent and switches to compact JSON.
- **Check the store name first.** A read against a store name that does not exist succeeds with an empty list, and can leave an empty store of that name on the server, which then appears in the Workbench store picker. Confirm the name with `event-stores list` before trusting an empty result; an empty list is not a healthy store.
- **Healthy take:** every seeded observer is listed in its expected state and the failed-partitions list is empty.
- **Faulted take:** the failed-partitions row names the expected observer and partition.
- Record the tail sequence number and the failed-partition rows before and after capturing. Equal values are the evidence that capturing changed nothing.

## Rejected append versus failed partition

A constraint violation is returned to the appender, and the rejected event is not stored. A failed partition is recorded when an observer fails while handling a stored event. Neither implies the other. Show a rejection only after the seed program observed one on this store, and keep it a separate shot. `cratis-chronicle-constrain-append` (in `cratis/chronicle`) owns how a constraint is declared.
