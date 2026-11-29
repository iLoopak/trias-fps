using System.Collections.Generic;
using UnityEngine;

namespace Trias.Native
{
    // Hulls between 30 Hz snapshots. The server alone moves vehicles; nothing here changes what it decides.
    // - Other players' hulls move exactly like remote pilots (Avatar.Receive/Tick): each snapshot starts a segment
    //   from where the hull was last drawn, at that frame's time, to the new snapshot, over the measured packet
    //   span; a snapshot that is late is bridged along the hull's reported heading and speed (at most 45 ms).
    //   Before, every hull was set straight from the snapshot, so at 60 fps it moved, stood, moved, stood.
    // - The hull we drive is drawn rigidly with our view: the driving view already travels from the snapshot
    //   toward the next tick at the hull's speed (DriveView), so the hull takes the same offset, and its heading
    //   turns at the rate of the last two snapshots on the same step clock. Otherwise the chase camera moved
    //   smoothly while the hull it frames jumped at 30 Hz in the middle of the screen.
    public sealed partial class TriasClient
    {
        readonly Dictionary<int, HullArt> vehicles = new Dictionary<int, HullArt>();
        bool hullSnapshots;

        sealed class HullArt
        {
            internal readonly Transform Body, Gun;
            internal WireValue Row;
            internal Vector3 Position, Snapshot;
            internal float Heading, SnapshotHeading, HeadingRate, ShownSpeed, PreviousShownSpeed, ServerSpeed;
            Vector3 from;
            float fromHeading, fromYaw, desiredYaw, fromPitch, desiredPitch, yaw, pitch;
            float got = -1, arrived = -1, previousTick, span = .043f;

            internal HullArt(Transform body, Transform gun) { Body = body; Gun = gun; }

            internal void Receive(WireValue hull, float now)
            {
                var at = new Vector3(hull[7].Float, .05f, hull[8].Float);
                float heading = hull[9].Float;
                bool alive = hull[5].Int > 0;
                bool respawned = Row != null && Row[5].Int <= 0 && alive;
                if (got < 0 || respawned || !alive || (at - Snapshot).sqrMagnitude > 36)
                {
                    Position = from = Snapshot = at;
                    Heading = fromHeading = SnapshotHeading = heading;
                    yaw = fromYaw = desiredYaw = hull[10].Float;
                    pitch = fromPitch = desiredPitch = hull[11].Float;
                    HeadingRate = 0;
                    got = arrived = now;
                    Row = hull;
                    return;
                }
                float packetSpan = Mathf.Clamp(now - arrived, .025f, .067f);
                span = Mathf.Lerp(span, packetSpan + .007f, .22f);
                // Turn rate per server tick, for our own hull's heading between snapshots.
                HeadingRate = Mathf.Clamp(Mathf.DeltaAngle(SnapshotHeading * Mathf.Rad2Deg, heading * Mathf.Rad2Deg) * Mathf.Deg2Rad / Motor.Tick, -6, 6);
                from = Position; fromHeading = Heading; fromYaw = yaw; fromPitch = pitch;
                Snapshot = at; SnapshotHeading = heading; desiredYaw = hull[10].Float; desiredPitch = hull[11].Float;
                arrived = now;
                got = previousTick > 0 && now - previousTick < .05f ? previousTick : now;
                Row = hull;
            }

            Vector3 Velocity => Row == null || Row.Count <= 12 ? Vector3.zero
                : new Vector3(-Mathf.Sin(SnapshotHeading) * Row[12].Float, 0, -Mathf.Cos(SnapshotHeading) * Row[12].Float);

            // Another player's hull, or an empty one.
            internal void Tick(float now)
            {
                float dt = Mathf.Clamp(now - previousTick, 0, .05f);
                previousTick = now;
                Vector3 old = Position;
                float t = Mathf.Clamp01((now - got) / span);
                Position = Vector3.Lerp(from, Snapshot, t);
                Heading = Mathf.LerpAngle(fromHeading * Mathf.Rad2Deg, SnapshotHeading * Mathf.Rad2Deg, t) * Mathf.Deg2Rad;
                yaw = Mathf.LerpAngle(fromYaw * Mathf.Rad2Deg, desiredYaw * Mathf.Rad2Deg, t) * Mathf.Deg2Rad;
                pitch = Mathf.Lerp(fromPitch, desiredPitch, t);
                float missing = Mathf.Clamp(now - got - span, 0, .045f);
                if (missing > 0 && Row[5].Int > 0)
                {
                    var drift = Vector3.ClampMagnitude(Velocity * missing, 1.2f);
                    if (drift.sqrMagnitude > .0004f && !Physics.Linecast(Snapshot + Vector3.up * .7f, Snapshot + drift + Vector3.up * .7f,
                            TriasWorld.TerrainMask, QueryTriggerInteraction.Ignore))
                        Position += drift;
                }
                Measure(old, dt);
                Place();
            }

            // The hull we drive: the view's offset from the snapshot, and its gun on our own aim.
            internal void Drive(float now, Vector3 viewOffset, float fraction, float aimYaw, float aimPitch)
            {
                float dt = Mathf.Clamp(now - previousTick, 0, .05f);
                previousTick = now;
                Vector3 old = Position;
                Position = Snapshot + new Vector3(viewOffset.x, 0, viewOffset.z);
                Heading = SnapshotHeading + HeadingRate * Motor.Tick * fraction;
                yaw = aimYaw; pitch = aimPitch;
                from = Position; fromHeading = Heading; fromYaw = yaw; fromPitch = pitch; got = now;
                Measure(old, dt);
                Place();
            }

            // Diagnostic baseline (-trias-hull-snapshots): drawn straight from the latest snapshot, as before.
            internal void Raw(float now)
            {
                float dt = Mathf.Clamp(now - previousTick, 0, .05f);
                previousTick = now;
                Vector3 old = Position;
                Position = from = Snapshot; Heading = fromHeading = SnapshotHeading;
                yaw = fromYaw = desiredYaw; pitch = fromPitch = desiredPitch; got = now;
                Measure(old, dt);
                Place();
            }

            void Measure(Vector3 old, float dt)
            {
                if (dt <= 0) return;
                PreviousShownSpeed = ShownSpeed;
                ShownSpeed = new Vector2(Position.x - old.x, Position.z - old.z).magnitude / dt;
                ServerSpeed = Row != null && Row.Count > 12 ? Mathf.Abs(Row[12].Float) : 0;
            }

            void Place()
            {
                Body.SetPositionAndRotation(Position, Quaternion.Euler(0, (Heading + Mathf.PI) * Mathf.Rad2Deg, 0));
                Gun.rotation = Quaternion.Euler(-pitch * Mathf.Rad2Deg, (yaw + Mathf.PI) * Mathf.Rad2Deg, 0);
            }
        }

        void SyncVehicles(WireValue frame, float now)
        {
            foreach (var vehicle in frame["vehicles"].Items)
            {
                int index = vehicle[1].Int;
                if (!vehicles.TryGetValue(index, out var art))
                {
                    var body = TriasModels.Vehicle(world, vehicle[2].Text == "bastion", vehicle[3].Int, out var gun);
                    vehicles[index] = art = new HullArt(body, gun);
                }
                art.Body.gameObject.SetActive(vehicle[5].Int > 0);
                art.Receive(vehicle, now);
            }
        }

        // After the view is placed for this frame.
        void DrawVehicles(float now)
        {
            int driven = own != null && own[6].Int > 0 ? own[16].Int : -1;
            foreach (var pair in vehicles)
            {
                if (pair.Value.Row == null) continue;
                if (hullSnapshots)
                    pair.Value.Raw(now);
                else if (pair.Key == driven)
                    pair.Value.Drive(now, display - predicted.Position, StepFraction(now), WebYaw, Mathf.Clamp(WebPitch, -.66f, .67f));
                else
                    pair.Value.Tick(now);
            }
        }
    }
}
