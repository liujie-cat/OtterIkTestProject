using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using OtterLocomotion.Testing;

namespace OtterLocomotion.Playground
{
    // Same unmodified swimmer, current, camera and Q + click as manual play.
    static class ThrowPlaytest
    {
        public static void Start(string name, OtterControls controls, CrestRiver river, Camera cam,
            PickupPlaytest.Keys keys, Texture2D image, string output, bool video)
        {
            var pickup = controls.GetComponent<SurfacePickup>();
            var rider = controls.GetComponent<PathRider>();
            var limbs = controls.GetComponent<LimbStrokeAnimator>();
            controls.InputOverride = keys;
            bool stand = name.StartsWith("pickThrowStand", StringComparison.Ordinal);
            bool air = name.StartsWith("pickThrowAir", StringComparison.Ordinal);
            bool descending = name is "pickThrowAirDown" or "pickThrowAirLate";
            bool near = name.EndsWith("Near", StringComparison.Ordinal), mid = name == "pickThrowMid";
            bool sweep = name == "pickThrowSweep", flick = name == "pickThrowFlick";
            bool sprint = name == "pickThrowSprint", cruise = air || sprint || name == "pickThrowCruise";
            bool wall = name == "pickThrowWall", guard = name == "pickThrowGuard", repeat = name == "pickThrowAgain";
            var expected = stand ? SurfacePickup.ThrowPose.Lookout : air ? SurfacePickup.ThrowPose.Air : SurfacePickup.ThrowPose.Supine;
            int frame = 0, readyAt = -1, clicked = -1, released = -1, splash = -1, returnAim = -1;
            Vector3 shown = default, ringCentre = default;
            Ray clickRay = default;
            float capped = 0f;
            Transform head = null;
            Vector3[] skin = null;
            float gap = float.PositiveInfinity;
            int splashes = 0;
            Vector3 splashPoint = default;
            float splashHeightError = 0f;
            pickup.BallSplash += (point, _) =>
            {
                splashes++;
                splashPoint = point;
                splashHeightError = Mathf.Abs(point.y - river.Height(point));
            };
            void Check(bool ok, string reason)
            {
                if (!ok) throw new InvalidOperationException(reason);
            }
            void Capture(string file)
            {
                cam.Render();
                var old = RenderTexture.active;
                RenderTexture.active = cam.targetTexture;
                image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                RenderTexture.active = old;
                File.WriteAllBytes($"{output}/{file}.png", image.EncodeToPNG());
            }
            new GameObject("Throw test").AddComponent<MotionLabTick>().tick = Step;
            void Step()
            {
                if (Time.frameCount < 8) return;
                try
                {
                    int f = frame++;
                    Vector2 displayedPointer = keys.ScreenPosition;
                    Check(f < 1400, "No release or splash");
                    keys.GrabHeld = f >= 44 && f <= (guard ? 300 : 84);
                    keys.ClickDown = f == 84 || guard && f == 285;
                    keys.ScreenPosition = cam.WorldToScreenPoint(keys.GrabHeld ? pickup.Position(0)
                        : controls.SurfaceAimOrigin + Vector3.forward);
                    if (f < 290) return;
                    if (f == 290)
                    {
                        Check(controls.HoldingBall && !pickup.Busy && !controls.CanThrowBall, "Catch or Q latch");
                        head = OtterRig.FindActiveBone(controls.transform, OtterRig.Head);
                        skin = OtterRig.FollowingVertices(head).ConvertAll(head.InverseTransformPoint).ToArray();
                        if (wall)
                        {
                            var rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            rock.transform.localScale = new Vector3(.09f,.65f,.5f);
                            rock.transform.position = controls.FloatBallPosition + .245f * Vector3.right;
                        }
                    }
                    if (guard && f < 343)
                    {
                        keys.GrabHeld |= f is >= 310 and < 337;
                        if (f == 336) Check(controls.CanThrowBall, "Could not rearm Q");
                        if (f == 340) Check(!controls.CanThrowBall && controls.HoldingBall, "Q release did not cancel");
                        return;
                    }
                    if (guard)
                    {
                        keys.Dive = f >= 345 && f < 350;
                        if (f >= 355) keys.GrabHeld = true;
                        keys.ClickDown = f == 420;
                        Check(!controls.CanThrowBall && !pickup.InFlight && controls.HoldingBall, "Throw through Q latch or dive");
                        if (f < 455) return;
                        Check(controls.Gears.Underwater, "Dive command missed");
                        Debug.Log("[Throw] PASS guard");
                        EditorApplication.Exit(0);
                        return;
                    }
                    if (repeat && splash >= 0)
                    {
                        int t = f - splash;
                        // A full throw goes beyond pickup range. Swim back
                        // into reach first, just as a player must.
                        keys.Go = t >= 3 && t < 8;
                        var ball = pickup.Position(0);
                        keys.ScreenPosition = cam.WorldToScreenPoint(ball);
                        // Q slows the swimmer. Let the current and the previous
                        // catch determine when the landing is within the ring.
                        if (returnAim < 0)
                        {
                            Check(t < 170, "Could not swim back into pickup range");
                            if (Vector3.ProjectOnPlane(ball - controls.transform.position, Vector3.up).magnitude > pickup.radius) return;
                            returnAim = f;
                        }
                        int sinceAim = f - returnAim;
                        keys.GrabHeld = sinceAim <= 17;
                        keys.ClickDown = sinceAim == 17;
                        if (sinceAim == 17) Check(pickup.Available(0), "Landed ball not selectable");
                        if (sinceAim <= 17) return;
                        // Keep the same catch and recovery deadlines relative to the click.
                        if (sinceAim >= 180) Check(controls.HoldingBall, "Missed the returning ball");
                        if (pickup.Busy && sinceAim < 225) return;
                        Check(controls.HoldingBall && pickup.TargetIndex == 0 && !pickup.Busy, "Could not catch again");
                        Debug.Log("[Throw] PASS re-grab");
                        EditorApplication.Exit(0);
                        return;
                    }
                    keys.Go = cruise && (f is >= 310 and < 315 or >= 375 and < 380 || (air || sprint) && f >= 572);
                    keys.Back = stand && f is >= 312 and < 316 or >= 322 and < 326;
                    keys.JumpDown = air && f == 718;
                    int hold = sprint ? 715 : cruise ? 597 : stand ? 400 : 321;
                    if (f == hold && !air)
                    {
                        Check(!stand || controls.Gears.Upright, "Lookout command missed");
                        Check(!cruise || controls.Gears.Posture == Posture.Prone, "Not prone at Q");
                        Check(!sprint || controls.Gears.Dolphin, "No dolphin wave");
                    }
                    bool aiming = air ? (name == "pickThrowAirUp" ? f >= 731 : rider.JumpAirborne || released >= 0) : f >= hold;
                    keys.GrabHeld = aiming;
                    if (aiming)
                    {
                        // Aim on screen, independent of grip height and camera zoom.
                        Vector2 aim = wall ? new Vector2(.52f, .07f) : name == "pickThrowReverse" ? new Vector2(.02f, .54f)
                            : near ? new Vector2(.62f, .51f) : mid ? new Vector2(.73f, .61f)
                            : descending ? new Vector2(.985f, .54f) : new Vector2(.985f, .46f);
                        if (sweep)
                        {
                            float t = readyAt < 0 ? 0f : Mathf.SmoothStep(0f, 1f, (f - readyAt - 8) / 70f);
                            aim = Vector2.Lerp(new Vector2(.62f, .51f), aim, t);
                        }
                        keys.ScreenPosition = cam.ViewportToScreenPoint(aim);
                    }
                    if (video && f % 2 == 0 && f >= (air ? 676 : stand ? 300 : hold - 24)) Capture($"f{f:D4}");
                    if (controls.CanThrowBall && clicked < 0)
                    {
                        Check(pickup.AimPose == expected, "Incorrect pose");
                        if (readyAt < 0) readyAt = f;
                        if (video && f % 2 == 0) Debug.Log($"[Throw] cursor {f} {displayedPointer.x:F2} {displayedPointer.y:F2}");
                        if (sweep)
                        {
                            Vector3 point = pickup.PredictedHit - .082f * controls.BodyLength * Vector3.up;
                            Vector2 screen = cam.WorldToScreenPoint(point);
                            if (f - readyAt < 50) Check(Vector2.Distance(screen, displayedPointer) < 1f, "Aim lagged the mouse");
                            if (f - readyAt == 66) capped = Vector3.ProjectOnPlane(point - controls.FloatBallPosition, Vector3.up).magnitude;
                        }
                        float descentSpeed = name == "pickThrowAirLate" ? .8f * controls.BodyLength : .25f;
                        bool fire = air ? name == "pickThrowAirUp" || rider.JumpApexVisited &&
                            (!descending || controls.GetComponent<Rigidbody>().velocity.y < -descentSpeed)
                            : f - readyAt >= (sweep ? 94 : 24);
                        if (fire)
                        {
                            Check(wall == pickup.AimingAtObstacle, "Wrong contact type");
                            shown = pickup.PredictedHit;
                            ringCentre = controls.transform.position;
                            if (!wall)
                            {
                                Vector3 contact = shown - .082f * controls.BodyLength * Vector3.up;
                                Vector2 pixel = cam.WorldToScreenPoint(contact);
                                float miss = Vector2.Distance(pixel, displayedPointer);
                                Debug.Log($"[Throw] pointer={displayedPointer:F2} splash={pixel:F2} separation={miss:F3}px");
                                if (near || mid) Check(miss < 1f, "Splash missed the pointer");
                                else
                                {
                                    Vector3 start = controls.FloatBallPosition;
                                    start.y = contact.y;
                                    Vector2 origin = cam.WorldToScreenPoint(start);
                                    Vector2 offset = displayedPointer - origin;
                                    Check((pixel - origin).magnitude < offset.magnitude - 5f &&
                                        Vector2.Angle(pixel - origin, offset) < .1f, "Full throw did not clamp along the aim");
                                }
                            }
                            float Pad(LimbId id) => Vector3.Distance(limbs.ForePadPosition(id), controls.FloatBallPosition)
                                - .082f * controls.BodyLength;
                            Debug.Log($"[Throw] pad gaps {Pad(LimbId.FL):F4} / {Pad(LimbId.FR):F4} m");
                            Check(Mathf.Max(Pad(LimbId.FL), Pad(LimbId.FR)) < .012f * controls.BodyLength, "Detached grip");
                            Debug.Log($"[Throw] {name} click at {f} grip={controls.FloatBallPosition:F4} target={shown:F4} viewport={cam.WorldToViewportPoint(shown):F3}");
                            Capture("aim");
                            var viewport = cam.WorldToViewportPoint(shown);
                            Check(viewport.x > .03f && viewport.x < .97f && viewport.y > .04f && viewport.y < .96f,
                                "Throw marker outside the camera safe area");
                            clicked = f;
                            keys.ClickDown = true;
                            if (flick) keys.ScreenPosition = cam.ViewportToScreenPoint(new Vector2(.62f, .51f));
                            clickRay = cam.ScreenPointToRay(keys.ScreenPosition);
                        }
                    }
                    if (clicked >= 0 && f > clicked)
                    {
                        Check(!controls.HoldingBall && !pickup.Preview && !controls.CanThrowBall, "Did not release cleanly");
                        if (released < 0)
                        {
                            released = f;
                            Check(pickup.InFlight, "No ball in flight");
                        }
                        if (f == released + 6) Capture("flight");
                        if (pickup.InFlight)
                        {
                            Vector3 centre = pickup.Position(0);
                            foreach (Vector3 vertex in skin)
                                gap = Mathf.Min(gap, Vector3.Distance(head.TransformPoint(vertex), centre) - .082f * controls.BodyLength);
                        }
                        if (!pickup.InFlight)
                        {
                            if (splash < 0)
                            {
                                splash = f;
                                Capture("splash");
                                float error = Vector3.Distance(shown, pickup.LastHit);
                                float reach = Vector3.ProjectOnPlane(pickup.LastHit - ringCentre, Vector3.up).magnitude;
                                string comparison = flick ? "retargeted" : "error";
                                Debug.Log($"[Throw] {name} speed={pickup.LastSpeed:F3} range={pickup.LastRange:F4} reach={reach:F4} hit={pickup.LastHit:F4} {comparison}={error:F5} headGap={gap:F4}");
                                if (!wall) Check(near || mid || flick ? reach < pickup.radius : reach >= pickup.radius,
                                    "Wrong side of the pickup ring");
                                if (near || mid || flick)
                                {
                                    Vector3 contact = pickup.LastHit - .082f * controls.BodyLength * Vector3.up;
                                    float miss = Vector3.Cross(clickRay.direction, contact - clickRay.origin).magnitude;
                                    Debug.Log($"[Throw] click ray error={miss:F6}m");
                                    Check(miss < .003f, "Ballistic target missed the click");
                                }
                                if (sweep) Check(Mathf.Abs(capped - pickup.LastRange) < .025f, "Range kept growing past the limit");
                                if (!flick) Check(error < .003f, "Forecast mismatch");
                                Check(splashes == 1, "Splash count mismatch");
                                Check(splashHeightError < .001f, "Splash missed the live wave");
                                if (!wall) Check(Vector3.ProjectOnPlane(splashPoint - pickup.LastHit, Vector3.up).magnitude < .003f,
                                    "Splash moved off the horizontal target");
                                Check(gap >= (wall ? 0f : -.012f * controls.BodyLength), "Flight intersected the muzzle");
                            }
                            if (f < splash + 15) return;
                            Vector3 ball = pickup.Position(0);
                            Check(Mathf.Abs(ball.y - river.Height(ball)) < .045f, "Ball did not float");
                            Debug.Log($"[Throw] PASS {name} range={pickup.LastRange:F4}");
                            EditorApplication.Exit(0);
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[Throw] FAIL at {frame}: {e}");
                    EditorApplication.Exit(1);
                }
            }
        }
    }
}
