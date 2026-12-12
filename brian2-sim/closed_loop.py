"""Local stdio transport for the isolated Dreamer reciprocal experiment."""

import json
import sys

import brian2 as brian
import numpy as np


def peak_memory_bytes():
    if sys.platform != "win32":
        import resource

        peak = resource.getrusage(resource.RUSAGE_SELF).ru_maxrss
        return int(peak if sys.platform == "darwin" else peak * 1024)

    import ctypes
    from ctypes import wintypes

    class Counters(ctypes.Structure):
        _fields_ = [("size", wintypes.DWORD), ("faults", wintypes.DWORD)] + [
            (name, ctypes.c_size_t) for name in (
                "peak_working_set", "working_set", "peak_paged", "paged",
                "peak_nonpaged", "nonpaged", "pagefile", "peak_pagefile",
            )
        ]

    counters = Counters()
    counters.size = ctypes.sizeof(counters)
    current = ctypes.windll.kernel32.GetCurrentProcess
    current.restype = wintypes.HANDLE
    measure = ctypes.windll.psapi.GetProcessMemoryInfo
    measure.argtypes = [wintypes.HANDLE, ctypes.POINTER(Counters), wintypes.DWORD]
    if not measure(current(), ctypes.byref(counters), counters.size):
        raise OSError("Could not measure the Brian2 worker's peak memory")
    return counters.peak_working_set


class Substrate:
    def __init__(self):
        brian.prefs.codegen.target = "numpy"
        clock = brian.Clock(dt=1 * brian.ms)
        self.cells = brian.NeuronGroup(
            4,
            "dv/dt = (drive * gain - v) / (5 * ms) : 1\n"
            "drive : 1\n"
            "gain : 1",
            threshold="v > 0.60",
            reset="v = 0",
            method="euler",
            clock=clock,
        )
        self.monitor = brian.SpikeMonitor(self.cells)
        self.network = brian.Network(self.cells, self.monitor)
        self.cells.gain = [1.20, 1.05, 1.18, 1.02]
        self.network.store("initial")
        self.rates = np.zeros(4)

    def request(self, packet):
        operation = packet["op"]
        if operation == "reset":
            self.network.restore("initial")
            self.rates[:] = 0
        elif operation == "memory":
            return {"bytes": peak_memory_bytes()}
        elif operation == "step":
            duration = int(packet["ms"])
            drive = np.asarray(packet["drive"], dtype=float)
            if not 1 <= duration <= 100 or drive.shape != (4,) or not np.all(np.isfinite(drive)):
                raise ValueError("Invalid neural input")
            self.cells.drive = np.clip(drive, 0.0, 1.0)
            before = np.asarray(self.monitor.count[:]).copy()
            self.network.run(duration * brian.ms, namespace={})
            spikes = np.asarray(self.monitor.count[:]) - before
            self.rates[:] = np.clip(spikes * 6.0 / duration, 0.0, 1.0)
            return {"rates": self.rates.tolist(), "spikes": int(sum(spikes))}
        elif operation == "outcome":
            reward = float(packet["value"])
            if not np.isfinite(reward) or abs(reward) > 1.0:
                raise ValueError("Invalid experienced outcome")
            self.cells.gain = np.clip(self.cells.gain[:] + 0.07 * reward * self.rates, 0.75, 1.70)
        else:
            raise ValueError("Unknown neural command")
        return {"ok": True}


def main():
    substrate = Substrate()
    for line in sys.stdin:
        try:
            if len(line) > 4096:
                raise ValueError("Oversized request")
            result = substrate.request(json.loads(line))
        except (ValueError, TypeError, KeyError, OSError) as error:
            result = {"error": str(error)}
        print(json.dumps(result, allow_nan=False), flush=True)


if __name__ == "__main__":
    main()
