# Initial performance measurements

Measured December 2, 2026 on the local Windows development host, framework-dependent Release build, .NET 10.0.14. These are synthetic development measurements; published self-contained betas use .NET 10.0.15. They do not certify real-desktop startup, idle CPU, live download speed, high DPI or native installers.

## Navigation

The opt-in test command is `dotnet tests/DegenHub.Tests/bin/Release/net10.0-windows/DegenHub.Tests.dll --performance`. It warms a headless fixture window, visits all nine pages twenty times, forces layout/render ticks, and writes `artifacts/performance/navigation.json`. No real app operation, user preference or live release request is used. Timing has no pass/fail threshold.

| One local run | Before image reuse | After image reuse |
| --- | ---: | ---: |
| Page visits | 180 | 180 |
| Distinct image sources observed | 340 | 5 |
| Elapsed time | 3,430 ms | 2,043 ms |
| Process CPU time | 6,172 ms | 3,625 ms |
| Managed bytes allocated | 637,671,720 | 638,021,128 |

The deterministic finding is repeated image decoding: the window now keeps one immutable bitmap per curated app/brand asset and releases them on Close. Hiding to the tray keeps that live window and its bitmaps. Appearance changes and new visual controls reuse the sources. The rendered regression check verifies reuse across repeated page visits.

The timing comparison is illustrative, from one before/after pair on this host. It is not a guaranteed percentage improvement. Managed allocations were essentially unchanged: page/control rebuilding still dominates managed allocation, and this change does not claim lower overall memory consumption. CPU time can exceed elapsed time across threads.

## Packaged-host diagnostic startup

Five invocations of the local app host with `--beta-smoke-test` all returned zero: 522.2, 60.3, 58.7, 59.4 and 57.9 ms, measured around process start/wait. The first invocation is not a controlled cold-cache result. This diagnostic only checks the host, Skia and curated catalog; it does not open the full UI or load user settings. It must not be reported as full application startup time.

## Outstanding validation

Measure full native-window startup, idle CPU/working set with timer/tray combinations, real network transfers and native install/update/repair/uninstall in a Windows test VM. Browser/native desktop control was unavailable during this increment. No real managed app was installed, upgraded or removed to produce these results.
