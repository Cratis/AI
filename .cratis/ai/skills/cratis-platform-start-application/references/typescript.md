# Start an Arc application in TypeScript

## Scaffold with the template

`cratis new --language typescript -n <name> -o <name>` creates the `cratis` application with a TypeScript backend
(MongoDB only; Node.js `^22.19.0` or `>=24`). It needs a template set whose catalog lists
`Cratis.Templates.TypeScript` (1.11.0 and later); older sets get a message to run `cratis update`. Check
`cratis new cratis --language typescript --parameters` before passing a parameter.

## Without the template

For a hand-made TypeScript server, create a Node
project, then configure and verify the Arc HTTP host with `cratis-arc-host-application` (where installed). If that skill
is not installed, run this from the new project root (replace `pi` with your harness):

```sh
cratis ai install --profiles cratis/arc/server-typescript --harnesses pi --languages typescript
```

If TypeScript is only the frontend, scaffold for the chosen backend language instead. The `cratis`
template already includes a React frontend that calls the backend through generated proxies.
