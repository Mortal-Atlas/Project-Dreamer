# Third-party note for brain templates

This branch does not vendor a connectome. A longer package list lives on `feature/senses` and was not copied here.

## FlyWire

Do not bundle FlyWire data in this repository or in a shipped build. `IConnectomeFile` is only a description hook for an optional file kept outside the build. `NoConnectomeFile` is the default. The mushroom-body and central-complex templates are hand-specified sizes and index rules. They are not an extract.

The owner constraint for this scaffold is that FlyWire-derived data is non-commercial and stays out of the repo. The v783 connectivity deposit's Zenodo metadata previously reported license id `cc-by-4.0` ([record 10676866](https://zenodo.org/records/10676866)). That record was not re-opened for this commit, so the non-commercial constraint is the project rule here and the deposit's own license text is unverified on this branch. Read the file's license before any external load. Codex and image terms were not opened.

## Brian2

The existing sidecar is `brian2-sim/` and `ReplayFileWetware`. This scaffold does not copy it and does not add a package. Upstream Brian2 `LICENSE` at commit `81804b1` states CeCILL 2.1 ([source](https://github.com/brian-team/brian2/blob/81804b18cc2cf0d8159f972f8f6585c906ce4bdc/LICENSE)). That file was not re-opened for this commit.
