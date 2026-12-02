# Consume an extension package

Names are illustrative.

1. Point the system at the package. A version selector limits first resolution to a release line:

   ```screenplay
   secret CarrierApiKey
     description "The parcel carrier's API key"

   system Shipping
     extension "acme/parcel-carrier" version 2
     setting apiKey from secret CarrierApiKey
     setting region = "eu"
   ```

   The system declares no abilities of its own. It gets the contract's abilities, triggers (`Shipping.ParcelDelivered`) and components (`component Shipping.TrackingWidget tracking` on a screen).
2. From the model root run `cratis extension restore`. It resolves the reference, checks the signature and the allow-list in `.cratis/extensions.json`, and writes `screenplay.lock`. In an interactive terminal it may ask to trust a new publisher. An agent or CI fails `Unallowed` instead, so report it to the owner and do not add the publisher yourself.
3. Review the lock entry (`resolved`, `version`, `digest`, `contract`, `publisher`) and commit it with the allow-list.
4. In CI run `cratis extension restore --locked`. It never resolves a range and exits `5` for a reference the lock does not pin.
5. Run the model with `cratis run ./model -e <environment>`. Every contract setting and named secret must be set in that environment (`systems.<System>.<setting>`, `secrets.<Name>`). Use `cratis config --requires ./model` to list what is missing and `cratis config set secrets.<Name>` to set a secret.

## Moving to a newer release

Run `cratis extension update Shipping --dry-run`. Review the contract changes and any incompatible uses, then run it without `--dry-run`. Use `--allow-incompatible` only when you will fix the model uses it reports.

## Offline and mirrors

On a trusted machine run `cratis extension vendor ./vendor` (or `oci://registry.internal/mirror`). Then run `cratis extension restore --locked --source ./vendor` where the original registry is unreachable. With `--source`, a miss fails; it never falls back to the origin.

npm extension packages vendor to folders only; they cannot be mirrored to an `oci://` destination. With `--source`, an npm package always fails verification, even from a signed folder copy, because its registry's signing key cannot be verified offline. In a mixed lock, OCI packages still vendor and restore while the npm references are reported as failures when vendoring to `oci://` or restoring with `--source`. For an npm extension in an isolated network, either keep the npm registry reachable for restore, or vendor on the trusted machine into the `extensions/` folder beside the lock (`cratis extension vendor ./Model/extensions --root ./Model`) and commit it. The compiler then reads the locked contract from that folder and still checks its contract hash against the lock, but its signature is not re-verified inside the network. The folder only feeds compilation; for runtime package loading see `cratis run`.

For compiling only (contracts, no packages), `screenplay restore [<folder>]` pins and restores contracts from a local directory laid out `<full reference>/<version>/contract.play` (`--source <directory>` or `SCREENPLAY_EXTENSION_SOURCE`). `--update` re-resolves every reference to the newest in range, `--locked` never resolves (exit `1` on an unpinned reference), and `--vendor` copies the contracts into the model's `extensions/` folder so they can be committed. Every other compiling command fails on an unpinned reference (`PLAY1107`) or an unrestored contract (`PLAY1108`).

## When something is refused

A changed digest or contract, an altered or unallowed publisher, or a bad signature is a refusal. Fail the gate and report it. Do not relock, edit hashes or widen the allow-list to get past it.
