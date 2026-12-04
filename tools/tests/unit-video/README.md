# Battle standee video regression checks

Run from the project root with the .NET 8 SDK and Python 3:

```sh
python3 tools/verify-unit-video.py
```

Pass `--engine-managed <Editor Contents/Managed/UnityEngine>` to also type-check the complete `UnitView` and the HUD prediction hooks against the engine assemblies. The simulation runs the production playback, budget, texture pools, and paperdoll pose code with a fake decoder and GPU. It does not run the engine, `MediaCodec`, or the chroma-key shader. Run `python3 tools/project-preflight.py` before editor or Android builds.

## Playback contract

- A one-shot skill owns the display until it ends or its presentation window expires; movement signals only update what should play next. Missing move assets clear the previous registration.
- Prepare, seek and first-frame publication are separate. An unready output stays hidden; a handoff displays a still of the previous pose with that pose's geometry and alpha mode, or a static standee. The still is not an active idle loop.
- Only one decoder can write to each leased texture. Mobile defaults to six total sessions and 150 million estimated source pixels per second (`ResidentVideoBudget.MobilePixelsPerSecond`). Reservations consider dimensions and source frame rate, including warm decoders. These are tuning limits, not a measurement of codec throughput. An over-budget clip can play alone; if active actions or moves cannot yield enough, nothing is evicted. Waiting foreground requests retry as soon as a later frame observes freed capacity.
- Mobile leaves one session and a portion of pixel throughput free of speculation, with at most one standby per unit and one speculative prepare in flight across the battle. Entering local skill aim can replace an unused standby; it cannot take a decoder from active playback. Cancel releases the guessed session; submitting a skill leaves up to one second for the authoritative cast to adopt it. This does not buffer or submit any gameplay input. A tap that never entered aim is not guaranteed a warmed clip.
- Frozen views hold the existing pose. Death and death fades hold a confirmed idle frame or the static idle standee, never the current cast or movement pose. Hidden, backgrounded, disabled and dead views release decoders. A new battle cannot lose its leases when the previous battle clears its free caches.

## Android acceptance checklist

1. From a cold start, deploy Amber, hold and release movement, reverse directions, then use Double Shot and Arrow Rain while moving and at rest. Repeat and chain them. Check that the displayed move clip does not restart per input tick and that the cast is not replaced by an idle loop. A brief still or static standee while the correct clip warms up is expected; a black rectangle is not.
2. Repeat with more video-equipped units than the mobile session limit and with two instances of the same character. Record frame time, texture memory and time to first visible frame. Look for `[UnitView.Video]` warnings; `action window elapsed` in a development build means the action missed its first-frame window, not that it completed successfully.
3. During first-frame preparation and a visible cast, freeze/thaw, switch fog or dimension visibility, background and resume the app, and leave/re-enter battle. Check for old casts replaying, abandoned sessions, and a visible blank texture after context loss. Defeat Amber while drawing her bow: the cast must stop and the corpse must show her idle pose.
4. Test on a lower-end and a mid-range phone, using the project's shipping graphics mode. Include Kaeya's Frostgnaw: the source is 3062 x 1620 AVC High Level 5.0, a useful stress case. Keep the original art assets unchanged when comparing playback behavior.

Use a Development Build. On battle teardown, `[UnitView.VideoPerf]` reports successful request-to-publication latency buckets (p50/p95 upper bounds) by startup path (`Cold`, `WarmReady`, `WarmPending`, `AimReady`, `AimPending`), plus average time awaiting admission, prepare, seek, decode and retry. Expired actions are counted by stage, not treated as fast successes. This timer starts at the authoritative presentation request, not the input event or the device's physical display update. Compare with the same actor, clip and scripted crowd; profile rendered frame time separately and collect enough samples per path before interpreting p95.
