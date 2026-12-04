# Capture a freshly generated project

A template shot claims "this is what the command gives you", so generate the project from the published template package, in a .NET environment that has never seen another template.

## Scaffold in a private .NET home

`dotnet new` keeps installed template packages and its cache under the .NET CLI home, which is the user's home directory unless `DOTNET_CLI_HOME` says otherwise. Set both before the first `dotnet` command, including `list` and `install`, so the real template set is neither shown nor changed.

This recipe is for macOS or Linux. On Windows, .NET finds the user profile without consulting `HOME`, so run the scaffold in a Linux container or under a separate operating-system account created for the shot.

```bash
: "${scratch:?set scratch to an empty directory created for this shot}"
export HOME="$scratch/home" DOTNET_CLI_HOME="$scratch/dotnet" DOTNET_NOLOGO=1
mkdir -p "$HOME" "$DOTNET_CLI_HOME" "$scratch/out"
dotnet new install Cratis.Templates
dotnet new list cratis
dotnet new cratis-chronicle-console -n Demo -o "$scratch/out/Demo"
```

- **Version.** `dotnet new install` prints the package version it installed. Record it with the shot, so a later regeneration can say what changed. Record the .NET SDK version from `dotnet --version` beside it, because the templates target a specific SDK.
- **Short name.** Take it from the `Short Name` column of `dotnet new list cratis`, and read the options with `dotnet new <short-name> --help`. Several templates share the short name `cratis` and are told apart by language, so pass the language option that help shows when the shot is of one of them.
- **Post-creation actions.** Templates run actions after generating files, such as restoring packages or installing frontend dependencies, and some run scripts. Preview them with `--dry-run`, which lists every file and action without creating anything. For a template that runs scripts, decide with `--allow-scripts yes` or `--allow-scripts no` instead of leaving a prompt in a recording; a template without script actions rejects the option, so add it only where help or the dry run shows it applies.
- **Output folder.** `-o` puts the project under the scratch directory, and `-n` sets the name that appears in file names and namespaces. Choose a name fit to publish.

## What to capture

- The command and its printed result: record them with a tape, as in [terminal clips](terminal-clips.md), started with the same exported variables.
- The generated tree or a file: capture it from the output folder. Show paths relative to the project root, because an absolute scratch path carries the user name.
- The generated application running: only after the check below.

## Run the generated application only against its own Chronicle

A generated application that uses Chronicle connects to the default local address, port 35000 on `localhost`, and its Compose file publishes fixed host ports. When Compose fails to start, or another Chronicle already holds that port, the application appends its events to whatever server is listening. Prove the endpoint belongs to this project before running anything:

```bash
set -euo pipefail
cd "$scratch/out/Demo"
project="shots-$(basename "$scratch")"
lsof -nP -iTCP:35000 -sTCP:LISTEN && { echo "port 35000 is already in use" >&2; exit 1; }
docker compose -p "$project" up -d
trap 'docker compose -p "$project" down -v' EXIT
cid="$(docker compose -p "$project" ps -q chronicle)"
[ "$(docker inspect --format '{{.State.Running}}' "$cid")" = true ]
docker port "$cid" 35000/tcp | grep -qx '127.0.0.1:35000'
```

- Apply the local-daemon checks and the health wait from [seeded Chronicle](seeded-chronicle.md), with this `cid` and port 35000.
- `lsof` must find no listener before `up`; the last two lines must show this project's Chronicle container running and holding the port afterwards. Any failure stops the script before the application runs.
- Read the service name and the published ports from the generated Compose file; `chronicle` is the service in the console template. Every published port must be free, not only 35000.
- A unique `-p` project name keeps `down -v` from touching another checkout's containers or volumes.
- Then run the application as its generated README says, inside the same script, and capture terminal output with a tape or a web page as a [browser still](browser-stills.md).

## Finish

Remove only the scratch directory and what the script started. Do not run `dotnet new` with the real home to compare before and after: a `dotnet` command there can itself write first-use state or caches. The evidence that the real home is untouched is that every `dotnet` command in the script ran with the private homes exported.
