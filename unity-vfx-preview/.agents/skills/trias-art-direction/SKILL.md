---
name: trias-art-direction
description: Art-direct Unity lighting, materials, landmarks, and representative first-person visuals for TRIAS.
---

# Art direction

Read [the TRIAS art direction](../../../ART-DIRECTION.md) and its Relay production notes before material, light, or composition changes.
Relay has a scoped Built-in Forward profile in `TriasWorld.RelayLight.cs`. Keep the star, shadow direction, and planetary illumination on the same vector. Preserve cool fill in shade and a controlled highlight shoulder.
Use the Standard ceramic, graphite and alloy families and authored response maps. Treat large architectural surfaces and small machined components separately to avoid oversized brush texture on gantries.
Evaluate new looks on Relay, Pulse, and Vektor from gameplay cameras before applying them to other arenas or classes.

For close-range environments, use [the Blender kit](../../../ENVIRONMENT-KIT.md). Relay's phase gap reads through aligned retainers and a continuous pressure hull. In Kordilera, use inclined structural bedding, exposed rock faces and outward branching crowns. Review at eye height with the horizon and HUD cropped when possible. Check thin overlapping plates for coplanar shading before adding further finish detail.

For weapons, check the neutral silhouettes in [the weapon identity guide](../../../WEAPON-IDENTITY.md). Evaluate mass and negative space before tuning finish or accent.

For Kordilera, compare the water shelf, wet silt and central current together from the crossing camera. Check both deflector feet against the projected deck edge. The revised water and bank treatment still needs native screenshot approval.

Meridian uses the same polished mineral section on fitted panels and the suspended quarry pages. Keep the north-facing silhouette clear of the ringed planet. Preserve the texture coordinates from before separation when changing an individual page or its motion. Use the optional Meridian views in the native environment probe to check both scales.

Before changing any arena look, render the fixed HUD-free review shots with `tools/unity/art-review.sh <out> [shot-or-arena,...]` (about 11 s per arena) and open the PNGs. `TRIAS_ART_TUNE="ascale=2;seam=.5;stone=1;sat=.5;amb=1.1"` lets you try architecture and ambient variants without code changes. Keep large ceramic fields monolithic (plate-toned seams, ≥7 m period). Keep shade neutral with warm ground bounce, and keep faction colour on helmet, chest and shoulders only. The decisions and rejected variants are in ART-DIRECTION.md, "Vizuální přestavba".

`TRIAS_ART_PICK=2` also reports large distant structures and each object's bounds; use it when a background or ceiling surface is not where the name suggests. `TRIAS_ART_PERF=60` adds the median/p95 CPU time of `Camera.Render` plus draw, SetPass and triangle counts per shot. For a before/after, run it on the branch and on the `main` versions of the world scripts with the same probe, and report it as editor CPU submission time, not GPU or player frame time.

Review gameplay events with the `fx-*` shots: they fire the shipped `RelayEffects` (built through `BuildTrias.CreateEffects`) and capture after `EventAge` seconds, so compare early, mid and late frames. Show what an event means through plate geometry (layers that separate, shells pushed apart, plates converging on a respawn) rather than more particles. Check that tinted fragments stay readable against Relay's pale decks.

For flicker, set `TRIAS_ART_ZFIGHT=1` (renders each shot again 7 mm aside and writes `<shot>-zdiff.png`) and `TRIAS_ART_PIXELS` (lists coplanar surfaces under pixels). For invisible surfaces, `TRIAS_ART_COLLIDERS=1` ray-probes gameplay colliders not covered by a visible mesh and reports `gap_m`: centimetres mean a fitting error, metres a missing surface. Props placed with `BlenderParts.Fit` must fill their gameplay box, its top and corners, because Fit maps the mesh bounds onto the box. Frame, cap or square a rounded form rather than leaving it inside the box. Use the `prop-*` shots for the fitted Vanta and Meridian props. Anomalous mineral that should read as solid stone uses `TRIAS/Mineral Solid` (world-space agate). Floors read as construction through `ArchitectureFinish.Bay` (cast bays, joints and hatches) rather than more seams. Contact skirts and other ground decals must check for floor under their corners so they never hang over a channel or shaft.

## Before the Drop

Home uses an ivory die-cut boarding pass with an orange tear-off deployment action. The orbital shipyard is a generated distant scenery plate. A real pilot, aperture and shuttle occupy the foreground. Match configuration uses one wide arena capture. Pilot and armory selection occupy two physical bays under the disposable hangar root. Four pilots stand on individual cradles. The armory has four wall clamps around a central service lift. Project each model's hit region and nameplate from its current world position. Keep keyboard focus on the item's ID when its slot changes. Compare the silhouette, nameplate and outermost mount together on a real render. The 1280 × 720 Metal captures in output/before-the-drop/overeni.LtRmCI show both bays before and after a selection.

Use the Paper, Plate and PorcelainInk tokens in TriasClient.Departure. Offset the pale header 6 logical pixels from its graphite support. Selected controls have a solid leading tab and dark ink. Use the bundled OFL Chakra Petch Bold for destinations and Barlow Semi Condensed for explanations. Preview Czech diacritics at window size. Layout uses the existing uniform 1280 × 720 fit and the camera offsets the subject in the same coordinate space.

Only UpdateLobby frames the hangar. The departure camera settles in 180 ms, immediately at zero camera motion. The two exhibit bays cut directly to their own framing. Tab, Shift+Tab and Enter follow visible enabled actions. Rotation also has keyboard-accessible buttons. Reuse the routed contact, seat, back and deployment sounds. Keep faction previews cosmetic. Store inspection models under the disposable hangar root. Their service motions use WeaponHandling and cannot send gameplay input.

Private native rooms stage players in the hangar on stage-create. A staging packet lists the roster and identifies its current host. Invites join that roster until the host sends stage-start. The server then admits the waiting sockets into one match. Quick play still enters directly. The transfer sheet shows the submitted request until joined, then uses the server arena and room while waiting for the first owned snapshot. The room manifest and invitation link are available in Esc once snapshots exist. Bot difficulty is configured on the server. Host status belongs to the staging room. There is no per-player readiness vote.

For native review copy tools/unity/departure-review-probe.cs to Assets/Scripts in a scratch project and build the normal native scene. Launch with TRIAS_DEPARTURE_REVIEW set to an output directory. Each page produces an actual backbuffer PNG and 180 steady-state frame intervals in the player log. Run at 16:9, 16:10 and ultrawide, in windowed and fullscreen modes. These staged captures cover layout only. Exercise room codes, denied joins, cancellation, repeated deployments, audio and focus through actual controls. The fresh Metal player capture in output/before-the-drop/overeni.66ZUzk covers Home, Hangár, Zbrojnice, local Relay TDM, its room manifest and return. The fixture drove client methods. Manual input, logo-free recognition and GPU timings remain open.
