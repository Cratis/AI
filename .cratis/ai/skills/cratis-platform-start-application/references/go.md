# Start an Arc application in Go

## Not supported in this SDK

There is no `cratis new` application template for Go. Create the service in a Go module, then
configure and verify the Arc HTTP host with `cratis-arc-host-application` (where installed). If that skill is not
installed, run this from the new project root (replace `pi` with your harness):

```sh
cratis ai install --profiles cratis/arc/go --harnesses pi --languages go
```
