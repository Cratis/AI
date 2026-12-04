# Capture a freshly generated project

A template shot claims "this is what the command gives you", so generate the project from the published template package, in a .NET environment that has never seen another template.

## Scaffold in a private .NET home

`dotnet new` keeps installed template packages and its cache under the .NET CLI home, which is the user's home directory unless `DOTNET_CLI_HOME` says otherwise. Set both before the first `dotnet new` command, including `list` and `install`, so the real template set is neither shown nor changed.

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
- A running generated application: start it as its generated README says, then capture as a [browser still](browser-stills.md). Its dependencies, such as a Chronicle container, belong to the shot script too and are torn down with it.

## Finish

Remove only the scratch directory. The real template list is unchanged when `dotnet new list cratis`, run in a normal shell, prints what it printed before the shot.
