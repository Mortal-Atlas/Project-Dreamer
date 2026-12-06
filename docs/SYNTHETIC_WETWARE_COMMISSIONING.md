# Synthetic wetware commissioning

A standalone C# reference network supports 32–100,000 explicit cells with eight outgoing recurrent connections per cell. It uses a lattice-indexed topology, fixed inhibitory sources, one-millisecond spike transmission, leaky membrane dynamics, refractory counters, a population-rate readout, bounded eligibility updates, homeostatic thresholds, and dimensionless local resource recovery. Four exogenous streams drive distinct populations. The checkpoint stores the seed and all live numerical state, including queued spikes. It rebuilds fixed topology from the seed. The frozen control runs the same network while disabling outcome-dependent changes.

Master Handoff v7 documented a separate v0.1 package. Its ZIP and patch were unavailable in the supplied local material. This clean implementation uses a separate checkpoint format and has no compatibility guarantee with that package. It has no effect on existing Squires, the original Hebbian and statistical controls, Brain2 replay, or world saves.

## Controlled evidence

Tests measure sensory drive, subsequent rates after signed modulation, an unchanged frozen network, bit-for-bit continuation across checkpoint restoration, and rejection of a truncated checkpoint. The modulation check proves that a supplied outcome changes later numerical behavior. Household decision influence, automatic reward attribution, learned encoding and decoding, and benefit on an unfamiliar task still require controlled tests.

One loaded CPU run used seed 73, 200 warm-up steps and 1,000 measured steps per network. Each simulated second used constant four-channel drive. The machine has approximately 15.7 GiB of system RAM and an RTX 4070 Laptop GPU with 8,188 MiB of VRAM. The kernel used the CPU. Timing excludes construction, warm-up and serialization.

| Cells | Edges | Wall s per simulated s | Spikes during measured second | Checkpoint bytes |
| ---: | ---: | ---: | ---: | ---: |
| 128 | 1,024 | 0.0048 | 9,454 | 13,977 |
| 10,000 | 80,000 | 0.1271 | 713,356 | 1,092,825 |
| 100,000 | 800,000 | 1.1798 | 7,033,669 | 10,927,373 |

Reproduce with `dotnet test dotnet/DreamMachine.Core.Tests -c Release --filter 'FullyQualifiedName~LoadedNetworkThroughput' --logger 'console;verbosity=detailed'`.

The measured 100,000-cell network fell below real time by itself. The reference still sweeps every cell per simulated millisecond and only visits active outgoing edges in spike delivery. Test multiple opt-in Squires under the authoritative clock with real observations, paired decision/outcome IDs, and budget monitoring before selecting a larger scale. Structural adaptation, regeneration, resource transport, GPU execution, and per-Squire integration remain research work.
