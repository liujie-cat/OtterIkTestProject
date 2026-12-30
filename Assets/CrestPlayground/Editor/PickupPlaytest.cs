using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using OtterLocomotion.Testing;

namespace OtterLocomotion.Playground
{
    // Drive the actual keys, pointer, current and rig. Never set the swimmer's pose.
    static class PickupPlaytest
    {
        internal sealed class Keys : OtterControls.IInput, OtterControls.IPickupInput, OtterControls.IFlipInput, OtterControls.IJumpInput, IPocketInput
        {
            public PocketInput PocketKeys { get; set; }
            public bool Go { get; set; }
            public bool Back { get; set; }
            public bool Dive { get; set; }
            public Vector2 ScreenPosition { get; set; }
            public bool GrabHeld { get; set; }
            public bool ClickDown { get; set; }
            public bool FlipDown { get; set; }
            public bool JumpDown { get; set; }
        }

        // Use the playground camera and the actual bank colliders. The near
        // bank lies between the camera and the rock, outside the swimmer's lane.
        static void Rock(OtterControls controls, CrestRiver river, Camera camera, Keys input, SurfacePickup bag, bool remove)
        {
            river.current = 0f;
            bag.spawns[0] = new Vector2(.14f, .52f);
            bag.spawnKinds[0] = CatchKind.Shell;
            bag.SetReplayStyle(false);
            controls.InputOverride = input;
            int frame = 0, strikes = 0;
            Vector3 hit = default;
            bool docked = false, swung = false;
            var body = controls.GetComponent<Rigidbody>();
            BoxCollider rock = null, barrier = null;
            bag.Struck += (id, point) => { strikes++; hit = point; };
            void Check(bool ok, string why)
            {
                if (!ok) throw new InvalidOperationException(why);
            }
            BoxCollider Block(Vector3 centre, Vector3 size)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.position = centre;
                cube.transform.localScale = size;
                return cube.GetComponent<BoxCollider>();
            }
            new GameObject("Shore strike test").AddComponent<MotionLabTick>().tick = () =>
            {
                if (Time.frameCount < 8) return;
                try
                {
                    int t = frame++;
                    input.GrabHeld = t >= 26 && t <= 41;
                    input.ClickDown = t == 41;
                    input.PocketKeys = default;
                    if (t == 215)
                    {
                        Check(!bag.Busy && bag.HandItem == 0 && bag.KindOf(0) == CatchKind.Shell, "Missing shell");
                        Vector3 centre = controls.transform.position + Vector3.forward * .74f;
                        centre.y = river.Height(centre);
                        rock = Block(centre, new Vector3(.41f, .12f, .23f));
                        barrier = Block(centre - .37f * Vector3.forward, new Vector3(.32f, .36f, .06f));
                    }
                    input.ScreenPosition = camera.WorldToScreenPoint(rock
                        ? rock.bounds.center + Vector3.up * rock.bounds.extents.y : bag.Position(0));
                    if (t == 235 || t == 275) input.PocketKeys = new PocketInput { left = true };
                    if (t == 255)
                    {
                        Check(!bag.Busy && strikes == 0 && bag.KindOf(0) == CatchKind.Shell, "Struck through obstacle");
                        barrier.enabled = false;
                    }
                    if (t < 276) return;
                    docked |= bag.ApproachingStrike;
                    if (rock.enabled)
                    {
                        Vector3 root = body.position;
                        root.y = rock.bounds.center.y;
                        float clearance = controls.Gears.Upright ? .5f * controls.BodyLength : .52f * controls.RibbonLength;
                        Check(Vector3.Distance(root, rock.ClosestPoint(root)) >= clearance, "Hull crossed rock clearance");
                    }
                    if (bag.Action == PocketMove.Knock && !swung)
                    {
                        swung = true;
                        if (remove) rock.enabled = false;
                    }
                    if (t == 295) Check(docked, "No approach after clearing the lane");
                    if (t == 425) Check(swung, "Stalled at the dock before the strike");
                    if (t >= 550)
                    {
                        Check(swung && !bag.Busy && bag.HandItem == 0, "Strike did not finish with item in hand");
                        if (remove)
                        {
                            Check(strikes == 0 && bag.KindOf(0) == CatchKind.Shell, "Struck missing rock");
                            Debug.Log("[Pickup] pickRockGone PASS no impact on removed rock");
                            EditorApplication.Exit(0);
                            return;
                        }
                        Check(strikes == 1 && bag.KindOf(0) == CatchKind.ClamMeat, "Shell must open exactly once");
                        Check(Mathf.Abs(rock.bounds.min.z - hit.z) < .002f, "Hit missed the near face");
                        Debug.Log($"[Pickup] pickRock PASS blocked lane, clear approach and one impact at {hit:F3}");
                        EditorApplication.Exit(0);
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"[Pickup] rock FAIL at {frame} {bag.Notice} {e}");
                    EditorApplication.Exit(1);
                }
            };
        }

        // At 50 Hz check the entire gather / release, including the frame on
        // either side of each handoff. Angles are budgets for this rig.
        static void CheckMealArms(OtterControls controls, int frame, float[] previous)
        {
            var arms = controls.GetComponent<LimbStrokeAnimator>();
            float length = controls.BodyLength;
            int seen = 0;
            foreach (var ik in controls.GetComponentsInChildren<AdvancedTwoBoneIK>())
            {
                if (!OtterRig.TryClassify(ik, out var id) || !OtterRig.IsFore(id)) continue;
                int i = (int)id;
                seen |= 1 << i;
                Vector3 a = ik.root.bone.position, b = ik.mid.bone.position, c = ik.end.bone.position;
                float bend = Vector3.Angle(a - b, c - b);
                if (bend > 150f || (frame >= 0 && Mathf.Abs(bend - previous[i]) > 24f))
                    throw new InvalidOperationException($"{id} meal {frame} elbow {previous[i]:F1} -> {bend:F1}");
                previous[i] = bend;
                if (frame is not (14 or 21 or 27 or 33)) continue;
                // The swimmer's left/right swaps when it rolls on its back.
                var lateral = controls.transform.right;
                Vector3 outside = lateral * Mathf.Sign(Vector3.Dot(a - controls.transform.position, lateral));
                Vector3 pad = arms.ForePadPosition(id);
                if (Vector3.Dot(b - a, controls.transform.forward) > -.015f * length
                    || Vector3.Dot(b - c, outside) < .022f * length
                    || Vector3.Dot(c - pad, outside) < .004f * length
                    || Vector3.Dot(arms.ForePalm(id), outside) > -.82f
                    || Vector3.Angle(c - b, pad - c) > 46f)
                    throw new InvalidOperationException($"{id} meal {frame} reversed elbow or outward pad");
            }
            if (seen != 3) throw new InvalidOperationException("Missing meal forelimb IK");
        }

        // Track the rendered face and both distal pads, not just the inventory
        // event. The same checks run for a held fish and a clam on the chest.
        static void CheckMeal(OtterControls controls, SurfacePickup bag, int food, int frame)
        {
            var head = OtterRig.FindActiveBone(controls.transform, OtterRig.Head);
            var skin = Array.Find(controls.GetComponentsInChildren<SkinnedMeshRenderer>(),
                r => r.sharedMesh && r.sharedMesh.GetBlendShapeIndex("Savour") >= 0);
            if (!skin) throw new InvalidOperationException("Missing meal shapes");
            float eyes = skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex("Savour"));
            float chew = skin.GetBlendShapeWeight(skin.sharedMesh.GetBlendShapeIndex("Chew"));
            foreach (string side in new[] { "L", "R" })
            {
                int cuff = skin.sharedMesh.GetBlendShapeIndex("GripCuff" + side);
                if (cuff < 0 || Mathf.Abs(skin.GetBlendShapeWeight(cuff) - (frame == 50 ? 0f : 100f)) > 5f)
                    throw new InvalidOperationException($"Missing or stale wrist corrective {side} at {frame}");
                if (frame is not (14 or 27)) continue;
                // Inspect the skinned helper itself relative to its bind pose.
                // A flexed wrist must not pull the twist bone off the arm axis.
                var bones = skin.bones;
                string suffix = side == "L" ? ".l" : ".r";
                int roll = Array.FindIndex(bones, b => b && b.name == "leg_twist_dupli_001" + suffix);
                if (roll < 0) throw new InvalidOperationException("Missing forearm twist bone");
                Transform mid = bones[roll].parent;
                var bind = skin.sharedMesh.bindposes;
                var rest = (bind[Array.IndexOf(bones, mid)] * bind[roll].inverse).rotation;
                var delta = bones[roll].localRotation * Quaternion.Inverse(rest);
                Vector3 axis = mid.Find("foot_dupli_001" + suffix).localPosition.normalized;
                if (Quaternion.Angle(Quaternion.identity, delta) < 55f || Vector3.Angle(axis, delta * axis) > 17f)
                    throw new InvalidOperationException($"Missing axial forearm turn {side} at {frame}");
            }
            if (frame == 50)
            {
                if (bag.IsVisible(food) || eyes > .1f || chew > .1f)
                    throw new InvalidOperationException("Meal left a visible prop or expression behind");
                return;
            }
            if (bag.Action != PocketMove.Eat || !bag.IsVisible(food))
                throw new InvalidOperationException("Missing food during bite");
            if (frame == 33)
            {
                if (eyes < 90f) throw new InvalidOperationException("No satisfied squint");
                return;
            }
            var arms = controls.GetComponent<LimbStrokeAnimator>();
            var centre = bag.Position(food);
            float radius = .082f * controls.BodyLength * (frame == 14 ? 1f : .68f);
            float gap = Mathf.Max(Vector3.Distance(arms.ForePadPosition(LimbId.FL), centre),
                Vector3.Distance(arms.ForePadPosition(LimbId.FR), centre)) - radius;
            if (gap > .018f * controls.BodyLength) throw new InvalidOperationException($"Missed food by {gap:F4} m");
            if (frame == 14 || frame == 27)
            {
                Vector3 lip = head.position + (.285f * head.up + .039f * head.forward) * controls.BodyLength;
                if (chew < 70f || Mathf.Abs(Vector3.Distance(centre, lip) - radius) > .025f * controls.BodyLength)
                    throw new InvalidOperationException("Bite missed the lip or chin motion");
            }
        }

        // Run after picking and pocketing real scene objects. All times are
        // input frames at 50 Hz. The keys pass through the normal recognizers.
        static void Cargo(string test, int t, Keys input, SurfacePickup bag, OtterControls controls, Camera cam, int ate, ref int eventTick, ref bool slid)
        {
            void Check(bool ok, string reason)
            {
                if (!ok) throw new InvalidOperationException($"{test} t={t}: {reason}");
            }
            void Pass()
            {
                Debug.Log($"[Pocket] {test} PASS");
                EditorApplication.Exit(0);
            }
            input.Go = input.Back = input.GrabHeld = input.ClickDown = input.FlipDown = input.Dive = false;
            var cmd = new PocketInput();
            var gear = controls.Gears;
            bool isFlip = test == "pickCargoFlip";
            if (bag.SlidingItem >= 0)
            {
                Check(bag.IsVisible(bag.SlidingItem) && bag.Reserved(bag.SlidingItem), "hidden or selectable during slide");
                slid = true;
            }
            if (!isFlip && test != "pickCargoLookGrip" && t == 2) { cmd.slot = 1; cmd.toChest = true; }
            switch (test)
            {
                case "pickCargoChain":
                case "pickCargoFull":
                    if (t == 8 && test == "pickCargoChain") cmd.slot = 2;
                    input.GrabHeld = t == 34 || t is >= 40 and <= 61;
                    if (t == 41) Check(bag.Action == PocketMove.Stow && bag.ChestItem == 0, "hand must go first");
                    if (t == 64 && test == "pickCargoChain")
                        Check(bag.Action == PocketMove.Take && bag.HandItem == 0, "skipped the two-paw lift");
                    if (t == 100)
                    {
                        if (test == "pickCargoChain")
                            Check(bag.PocketItem(0) == 1 && bag.PocketItem(1) == 0 && bag.ChestItem < 0, "wrong order");
                        else Check(bag.PocketItem(0) == 3 && bag.ChestItem == 0 && bag.IsVisible(0), "last slot lost chest item");
                        Check(bag.HandItem < 0 && !bag.Preview, "Q leaked into aim");
                        Pass();
                    }
                    break;
                case "pickCargoSwap":
                case "pickCargoSwapM":
                case "pickCargoSwapSwim":
                    bool direct = test != "pickCargoSwap";
                    if (test == "pickCargoSwapSwim")
                    {
                        input.Go = t == 37;
                        input.ScreenPosition = cam.WorldToScreenPoint(controls.SurfaceAimOrigin + Vector3.forward * 1.8f);
                        if (t == 90) Check(gear.Gear == Gear.Slow, "lost swim input during swap");
                    }
                    if (direct && t == 7) cmd.slot = 2;
                    if (t == 30)
                    {
                        if (direct) cmd.mount = true;
                        else { cmd.slot = 2; cmd.toChest = true; }
                    }
                    if (t > 30 && t <= 90)
                    {
                        Check(!slid && !bag.AwaitingDrop && bag.Reserved(0) && bag.Reserved(1), "swap dropped an item");
                        if (t == (direct ? 39 : 50)) Check(bag.ChestGlance > .8f, "missed glance");
                        Check(bag.IsVisible(0) && bag.IsVisible(1), "swap hid an item");
                        float length = controls.BodyLength;
                        Vector3 seat = bag.ChestMount.position;
                        float old = Vector3.Distance(bag.Position(0), seat) / length;
                        float next = Vector3.Distance(bag.Position(1), seat) / length;
                        Check(Vector3.Distance(bag.Position(0), bag.Position(1)) > .164f * length, "items intersected");
                        if (bag.ChestItem == 0)
                        {
                            Check(bag.HandItem == 1 && old < .02f, "old item moved before lift");
                            if (next < .18f) eventTick = t;
                        }
                        else
                        {
                            Check(eventTick >= 0 && bag.HandItem == 0 && bag.ChestItem == 1, "skipped side placement");
                            if (old < .03f) Check(next > .15f, "settled before the paws lifted");
                            var arms = controls.GetComponent<LimbStrokeAnimator>();
                            foreach (var paw in new[] { LimbId.FL, LimbId.FR })
                            {
                                float gap = Vector3.Distance(arms.ForePadPosition(paw), bag.Position(0)) / length - .082f;
                                Check(Mathf.Abs(gap) < .018f, $"{paw} missed the lifted item by {gap:F4} BL");
                            }
                        }
                        if (t == 90) Check(!bag.Busy && bag.HandItem == 0 && bag.ChestItem == 1 && next < .02f
                            && bag.PocketItem(1) < 0, "swap did not finish in paws and on chest");
                    }
                    if (test == "pickCargoSwapM" && t == 91) { cmd.slot = 3; cmd.toChest = true; }
                    if (test == "pickCargoSwapM" && t == 93)
                        Check(bag.PocketItem(2) == 2 && bag.HandItem == 0 && bag.ChestItem == 1, "third item displaced cargo");
                    input.GrabHeld = t is 94 or 99;
                    if (t == 123)
                    {
                        Check(bag.Stored(0) && bag.HandItem < 0 && bag.ChestItem == 1, "could not stow the old item");
                    }
                    input.GrabHeld |= t == 129 || t is >= 134 and <= 155;
                    if (t == 192)
                    {
                        Check(bag.Stored(0) && bag.Stored(1) && bag.HandItem < 0 && bag.ChestItem < 0, "empty paw chain failed");
                        Pass();
                    }
                    break;
                case "pickCargoLookGrip":
                case "pickCargoLookLift":
                case "pickCargoLookChest":
                case "pickCargoLookBoth":
                    // In Grip the paws still hold the stone from the actual pickup.
                    // In Both a shell is carried while the stone rests on the chest.
                    bool onChest = test is "pickCargoLookChest" or "pickCargoLookBoth";
                    if (test == "pickCargoLookLift" && t == 9) cmd.mount = true;
                    int held = !onChest ? 0 : test == "pickCargoLookBoth" ? 1 : -1;
                    if (held == 1 && t == 9) cmd.slot = 2;
                    input.Back = t is 35 or 42 || onChest && t is 60 or 67;
                    if (t == 52)
                        Check(onChest ? bag.AwaitingDrop && bag.ChestItem == 0 && !gear.Upright :
                            !bag.AwaitingDrop && !slid && gear.Upright, "wrong first lookout decision");
                    if (t >= 30)
                    {
                        Check(bag.HandItem == held && controls.HoldingBall == (held >= 0), "changed hand during lookout");
                        Check(bag.SlidingItem < 0 || onChest && bag.SlidingItem == 0, "released wrong item");
                        if (held >= 0)
                        {
                            Check(bag.IsVisible(held) && bag.Reserved(held), "held item vanished or became available");
                            var pads = controls.GetComponent<LimbStrokeAnimator>();
                            Vector3 centre = bag.Position(held);
                            float gap = Mathf.Max(Vector3.Distance(pads.ForePadPosition(LimbId.FL), centre),
                                Vector3.Distance(pads.ForePadPosition(LimbId.FR), centre)) / controls.BodyLength - .082f;
                            Check(gap < .018f, $"paws separated by {gap:F4} BL");
                        }
                    }
                    if (t == 157)
                    {
                        Check(gear.Upright && controls.LookoutViewScale() > 1.41f && !bag.AwaitingDrop, "lookout incomplete");
                        Check(ate == 0 && bag.ChestItem < 0 && slid == onChest &&
                            (!onChest || !bag.Reserved(0) && bag.IsVisible(0)), "wrong destination for stone");
                        Pass();
                    }
                    break;
                case "pickCargoLook":
                case "pickCargoKeep":
                    if (t == 9) cmd.slot = 2;
                    if (t == 34) cmd.eat = true;
                    input.Back = t is 35 or 42 || test == "pickCargoLook" && t is 48 or 55;
                    if (t == 46)
                        Check(bag.AwaitingDrop && !gear.Upright && bag.Action == PocketMove.Eat && bag.ChestGlance > 0f,
                            "one double S must only warn while chewing");
                    if (t == 56) Check(ate == 0 && !gear.Upright, "left before swallowing");
                    if (t == 66)
                    {
                        Check(ate == 1 && bag.HandItem < 0 && !bag.IsVisible(1), "did not hurry the meal");
                        if (test == "pickCargoKeep")
                        {
                            Check(!gear.Upright && bag.ChestItem == 0 && bag.AwaitingDrop, "unconfirmed request dropped cargo");
                            cmd.mount = true;
                        }
                        else Check(gear.Upright && !bag.AwaitingDrop, "lost confirmed lookout");
                    }
                    if (test == "pickCargoKeep") input.GrabHeld = t is 70 or 77;
                    if (t == 143)
                    {
                        Check(ate == 1 && (test == "pickCargoKeep" ? bag.Stored(0) && !gear.Upright :
                            !bag.Reserved(0) && bag.IsVisible(0) && gear.Upright), "wrong cargo after eating");
                        Pass();
                    }
                    break;
                case "pickCargoScoop":
                case "pickCargoFlank":
                    bool scoop = test == "pickCargoScoop";
                    bag.SetReplayStyle(scoop);
                    input.GrabHeld = t is >= 10 and <= 20 || scoop && t is >= 31 and <= 39;
                    input.ClickDown = t == 20 || scoop && t == 39;
                    input.ScreenPosition = cam.WorldToScreenPoint(bag.Position(1));
                    if (t == 26) Check(scoop ? bag.AwaitingDrop && !bag.Busy : !bag.AwaitingDrop && bag.Busy, "wrong mid-curve risk");
                    if (t == 200)
                    {
                        Check(bag.HandItem == 1 && (scoop ? !bag.Reserved(0) && bag.IsVisible(0) : bag.ChestItem == 0), "pickup cargo lost");
                        Pass();
                    }
                    break;
                case "pickCargoFlip":
                    input.ScreenPosition = cam.WorldToScreenPoint(controls.SurfaceAimOrigin + Vector3.forward * 1.8f);
                    input.Go = t is 4 or 14;
                    if (t > 100 && gear.Posture == Posture.Prone && eventTick < 0 && t % 20 == 0)
                        input.FlipDown = true;
                    if (t > 100 && eventTick < 0 && gear.Posture == Posture.Supine && bag.CanWithdraw)
                    {
                        eventTick = t;
                        cmd.slot = 1;
                        cmd.toChest = true;
                    }
                    if (eventTick < 0) break;
                    int since = t - eventTick;
                    input.FlipDown = since is 9 or 22;
                    if (since == 16) Check(gear.Posture == Posture.Supine && bag.AwaitingDrop && bag.ChestItem == 0, "F did not warn");
                    if (since == 176)
                    {
                        Check(gear.Posture == Posture.Prone && slid && !bag.Reserved(0) && bag.IsVisible(0), "F did not release");
                        Pass();
                    }
                    break;
                case "pickCargoHand":
                    if (t == 6) cmd.slot = 2;
                    input.Go = t is 36 or 54 or 74;
                    if (t == 66) Check(bag.AwaitingDrop && bag.ChestItem == 0, "W did not warn");
                    if (t >= 34) Check(bag.HandItem == 1 && bag.IsVisible(1), "lost held item");
                    if (t == 255)
                    {
                        Check(slid && !bag.Reserved(0) && gear.Posture == Posture.Prone, "W did not complete");
                        Pass();
                    }
                    break;
                case "pickCargoConsent":
                    input.FlipDown = t == 6;
                    input.Go = t == 12 || t is >= 25 and <= 49 || t == 94;
                    input.Dive = t is 101 or 119;
                    if (t == 9) Check(!bag.AwaitingDrop, "rejected flip warned");
                    if (t == 18) Check(!bag.AwaitingDrop && gear.Gear == Gear.Slow, "safe acceleration warned");
                    if (t == 55) Check(bag.AwaitingDrop && gear.Gear == Gear.Slow && bag.ChestItem == 0, "hold counted twice");
                    if (t == 90) Check(!bag.AwaitingDrop && bag.ChestItem == 0, "warning timeout");
                    if (t == 108) Check(!gear.Diving && bag.AwaitingDrop && bag.ChestItem == 0, "cross-confirmed W with Space");
                    if (t == 220)
                    {
                        // RiverView hides floating objects when the camera goes under.
                        float surface = UnityEngine.Object.FindFirstObjectByType<Water>().HeightAt(bag.Position(0));
                        Check(gear.Diving && slid && !bag.Reserved(0) && Mathf.Abs(bag.Position(0).y - surface) < .06f,
                            "second dive did not release at the surface");
                        Pass();
                    }
                    break;
            }
            input.PocketKeys = cmd;
            Check(t < 900, "timeout");
        }

        static void Pocket(OtterControls controls, Camera camera, Keys input, SurfacePickup bag, string test)
        {
            bool diveMeal = test is "pickMealDive" or "pickMealHold";
            int setup = test switch
            {
                "pickCargoLookGrip" => 185, // Keep the first catch before the double-Q input.
                "pickCargoLookChest" or "pickCargoLookLift" => 230,
                "pickCargoFull" => 920,
                "pickCargoSwapM" => 690,
                "pickCargoScoop" or "pickCargoFlank" or "pickCargoFlip" => 230,
                _ => 460
            };
            // Keep the items within the next stroke's range without teleporting
            // the swimmer. Use the actual screen picker, grip and contact solver.
            for (int i = 0; i < 4; i++) bag.spawns[i] = new Vector2(.14f, .52f + .46f * i);
            bag.spawnKinds = new[] { CatchKind.Stone, CatchKind.Shell, CatchKind.Stick, CatchKind.FishMeat };
            // Keep unrelated floating samples out of the lookout sightline.
            if (test is "pickCargoLookGrip" or "pickCargoLookChest" or "pickCargoLookLift") Array.Resize(ref bag.spawns, 1);
            if (test is "pickCargoLookBoth" or "pickCargoLook" or "pickCargoKeep") Array.Resize(ref bag.spawns, 2);
            if (diveMeal) bag.spawnKinds[0] = CatchKind.FishMeat;
            if (test is "pickCargoLook" or "pickCargoKeep") bag.spawnKinds[1] = CatchKind.FishMeat;
            if (test is "pickCargoScoop" or "pickCargoFlank") bag.spawns[1] = new Vector2(.12f, 1.34f);
            controls.InputOverride = input;
            int frame = 0, ate = 0, eventTick = -1;
            bool slid = false;
            var previousElbow = new float[OtterRig.LimbCount];
            bag.Consumed += (id, at) => ate++;
            void Check(bool ok, string reason)
            {
                if (!ok) throw new InvalidOperationException(reason);
            }
            new GameObject("Pocket test").AddComponent<MotionLabTick>().tick = () =>
            {
                if (Time.frameCount < 8) return;
                try
                {
                    int i = frame / 230, t = frame % 230;
                    if (test.StartsWith("pickCargo", StringComparison.Ordinal) && frame >= setup)
                    {
                        Cargo(test, frame++ - setup, input, bag, controls, camera, ate, ref eventTick, ref slid);
                        return;
                    }
                    if (diveMeal && frame >= 155)
                    {
                        input.Dive = frame == 168 || test == "pickMealHold" && frame is > 168 and < 193;
                        input.PocketKeys = new PocketInput { eat = frame == 160 };
                        if (frame == 172) Check(bag.Action == PocketMove.Eat && !controls.Gears.Diving, "Dive interrupted bite");
                        if (frame == 191)
                        {
                            Check(controls.Gears.Diving && ate == 1 && bag.HandItem < 0 && !bag.IsVisible(0),
                                "Did not finish early and resume the one-shot dive");
                            Check(controls.Gears.Descending == (test == "pickMealHold"), "dive hold lost or stuck");
                        }
                        if (frame == 198)
                        {
                            Check(!controls.Gears.Descending && controls.Gears.Diving, "release after meal");
                            Debug.Log("[Pocket] PASS hurried bite before dive, consumed once");
                            EditorApplication.Exit(0);
                        }
                        frame++;
                        return;
                    }
                    int mealFrame = frame - (frame < 1079 ? 922 : 1080);
                    if (mealFrame is >= -1 and <= 50) CheckMealArms(controls, mealFrame, previousElbow);
                    if (mealFrame is 14 or 21 or 27 or 33 or 50)
                        CheckMeal(controls, bag, frame < 1079 ? 3 : 1, mealFrame);
                    input.GrabHeld = i < 4 && t >= 26 && t <= 41;
                    input.ClickDown = input.GrabHeld && t == 41;
                    input.ScreenPosition = camera.WorldToScreenPoint(input.GrabHeld ? bag.Position(i) : bag.ChestMount.position);
                    var cmd = new PocketInput();
                    if (i < 4)
                    {
                        // One tap, a long first Q and a click during
                        // a tap must not pack. Then double-tap each of four items.
                        if (i == 0 && t == 163) input.GrabHeld = true;
                        if (i == 1 && (t is >= 161 and < 180)) input.GrabHeld = true;
                        if (i == 2 && (t == 180 || t == 185))
                        {
                            input.GrabHeld = true;
                            input.ClickDown = t == 185;
                        }
                        if (t == 191) Check(!bag.Busy && bag.HandItem == i, "Missed gather " + i);
                        input.GrabHeld |= t is 191 or 192 or 198 or 199;
                        if (t == 199) Check((i == 3 || bag.Action == PocketMove.Stow) && bag.HandItem == i, "Second down did not start stowing");
                        if (t == 225)
                        {
                            for (int j = 0; j <= Mathf.Min(2, i); j++)
                                Check(bag.PocketItem(j) == j && !bag.IsVisible(j), "Slot overwritten or prop still visible");
                            Check(bag.HandItem == (i == 3 ? 3 : -1), "Full pocket lost the held item");
                        }
                    }
                    else switch (frame - 920)
                    {
                        case 1: cmd.eat = true; break;
                        case 47: Check(ate == 1 && !bag.IsVisible(3), "Fish meat not consumed"); cmd.slot = 2; cmd.toChest = true; break;
                        case 48: case 52: input.GrabHeld = true; break;
                        case 56:
                            Check(bag.ChestItem == 1 && bag.HandItem < 0 && !bag.Stored(1), "Double Q took chest cargo");
                            Check(!bag.Stow() && bag.ChestItem == 1, "Stow bypassed the paws");
                            cmd.slot = 1; break;
                        case 90:
                            Check(bag.ChestItem == 1 && bag.HandItem == 0, "Hand/chest mismatch");
                            cmd.left = true; break;
                        case 131:
                            Check(bag.KindOf(1) == CatchKind.ClamMeat && bag.HandItem == 0, "Missed chest strike");
                            cmd.stow = true; break;
                        case 159: cmd.eat = true; break;
                        case 207: Check(ate == 2 && bag.ChestItem < 0 && !bag.IsVisible(1), "Chest meal failed"); cmd.slot = 3; cmd.toChest = true; break;
                        case 211: Check(bag.ChestItem == 2, "Mount failed"); cmd.mount = true; break;
                        case 213: case 220: input.GrabHeld = true; break;
                        case 224:
                            Check(bag.Action == PocketMove.Take && bag.HandItem == 2 && !bag.Stored(2), "Skipped chest lift");
                            break;
                        case 235:
                            Check(bag.Action == PocketMove.Stow && bag.HandItem == 2, "Lost double Q during lift");
                            break;
                        case 250:
                            Check(bag.PocketItem(1) == 2 && bag.ChestItem < 0 && bag.HandItem < 0, "M then Q twice failed");
                            cmd.slot = 2; cmd.toChest = true; break;
                        case 269: Check(bag.ChestItem == 2, "Remount failed"); input.Go = true; break;
                        case 274: input.Go = false; break;
                        case 308: input.Go = true; break;
                        case 313:
                            Check(bag.AwaitingDrop && bag.ChestItem == 2 && controls.Gears.Gear == Gear.Slow, "First W turned over");
                            input.Go = false; break;
                        case 322: input.Go = true; break;
                        case 325: input.Go = false; break;
                        case 430:
                            Check(controls.Gears.Posture == Posture.Prone && bag.ChestItem < 0 && !bag.Reserved(2) && bag.IsVisible(2), "Roll did not release cargo");
                            Debug.Log("[Pocket] PASS hand-only double Q, M then double Q, tap/aim/click exclusions, capacity, hand, chest, impact, two bites, forearm twist and recovery, face recovery, hidden props, roll");
                            EditorApplication.Exit(0);
                            break;
                    }
                    input.PocketKeys = cmd;
                    frame++;
                }
                catch (Exception e)
                {
                    Debug.LogError($"[Pocket] FAIL at {frame} hand={bag.HandItem} slot={bag.Hovered} {bag.Notice} {e}");
                    EditorApplication.Exit(1);
                }
            };
        }

        public static void Start(OtterControls controls, CrestRiver river, Camera camera, string[] args)
        {
            int index = Array.IndexOf(args, "-case");
            string name = index < 0 ? "pick" : args[index+1];
            bool video = Array.IndexOf(args, "-riverFrames") >= 0;
            string output = "Library/RiverPlaytest/" + name;
            Directory.CreateDirectory(output);
            var target = new RenderTexture(1152,648,24);
            var image = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            camera.targetTexture = target;
            var keys = new Keys();
            var pickup = controls.GetComponent<SurfacePickup>();
            if (name is "pickRock" or "pickRockGone")
            {
                Rock(controls, river, camera, keys, pickup, name == "pickRockGone");
                return;
            }
            if (name is "pickPocket" or "pickMealDive" or "pickMealHold" || name.StartsWith("pickCargo", StringComparison.Ordinal))
            {
                river.current = 0;
                Pocket(controls, camera, keys, pickup, name);
                return;
            }
            if (name is "pickFlank" or "pickScoop") pickup.SetReplayStyle(name == "pickScoop");
            else if (Array.IndexOf(args, "-scoop") >= 0) pickup.SetReplayStyle(true);
            else if (Array.IndexOf(args, "-flank") >= 0) pickup.SetReplayStyle(false);
            if (name.StartsWith("pickThrow", StringComparison.Ordinal))
            {
                ThrowPlaytest.Start(name, controls, river, camera, keys, image, output, video);
                return;
            }
            if (name == "pickNear") pickup.spawns[0] = new Vector2(.13f, .15f);
            if (name == "pickFront") pickup.spawns[0] = new Vector2(.02f, .92f);
            if (name == "pickPort") pickup.spawns[4] = new Vector2(-.73f, 3.55f);
            controls.InputOverride = keys;
            int f = 0;
            bool guard = name == "pickGuard", sprint = name == "pickSprint";
            bool cruise = name is "pickCruise" or "pickPort" || sprint;
            bool raised = name == "pickRaised";
            bool roundTrip = name is "pickRoll" or "pickFlip" || raised;
            if (raised)
            {
                // Move the river before buoyancy initializes. Never move the swimmer.
                river.water.transform.position += Vector3.up * .35f;
                river.windSpeed = 4.2f;
            }
            bool nearby = name == "pickLookoutNear", prone = name is "pickLookoutProne" or "pickLookoutProneScoop";
            if (prone) pickup.SetReplayStyle(name == "pickLookoutProneScoop");
            if (nearby) pickup.spawns[0] = new Vector2(.045f, .59f);
            if (prone) pickup.spawns[0] = new Vector2(.47f, 2.35f);
            bool lookout = name == "pickLookout" || nearby || prone, slow = name == "pickSlow" || roundTrip;
            int click = sprint ? 470 : prone ? 385 : cruise ? 388 : lookout ? 150 : slow ? 152 : 84;
            int choice = name == "pickLeft" ? 1 : name == "pickBack" ? 2 : sprint ? 5 : cruise ? 4 : 0;
            bool approached = false, caught = false;
            Transform head = null;
            var chest = OtterRig.FindActiveBone(controls.transform, OtterRig.Chest);
            var hip = OtterRig.FindActiveBone(controls.transform, OtterRig.Hip);
            var contacts = controls.GetComponent<OtterWaterContacts>();
            var rider = controls.GetComponent<PathRider>();
            var buoyancy = controls.GetComponent<Buoyancy>();
            var body = controls.GetComponent<Rigidbody>();
            int exits = 0, released = -1;
            bool rolling = false;
            float exitY = 0f, exitRoot = 0f, wave = 0f;
            Quaternion lastChest = default, lastHip = default, lastHead = default;
            float chestStep = 0f, hipStep = 0f, headStep = 0f;
            Vector2 lastNose = default, lastMotion = default;
            float noseDelta = 0f;
            Vector3[] headSkin = null;
            float minClearance = float.PositiveInfinity;
            int closestFrame = 0;
            GameObject rock = null;
            Vector3 start = default;
            void Check(bool test, string message)
            {
                if (!test) throw new InvalidOperationException(message);
            }

            // Compare event heights in the water frame. The arc itself is free to
            // dive and turn. A second lift or plunge after it ends is a failure.
            void CheckRolls()
            {
                const int shift = 315;
                keys.FlipDown = false;
                if (f < shift) return;
                Check(f < 1300 && controls.HoldingBall && !pickup.Busy, "Missing catch or roll completion");
                if (f == shift)
                {
                    Check(controls.BackstrokeSteering, "Expected to start on the back");
                    Check(approached && minClearance >= -.012f, $"Pre-roll head gap {minClearance:F3} BL at {closestFrame}");
                }
                keys.Go = f < shift + 5;
                if (rolling && !rider.Maneuvering)
                {
                    released = f;
                    exits++;
                    Check(controls.Gears.Posture == (exits == 2 ? Posture.Supine : Posture.Prone), "Wrong roll destination");
                }
                rolling = rider.Maneuvering;
                if (released < 0) return;
                int age = f - released;
                if (age is 0 or 5 or 12 or 25 or 50)
                {
                    float root = body.position.y - buoyancy.SurfaceHeight;
                    float y = chest.position.y - buoyancy.SurfaceHeight;
                    if (age == 0)
                    {
                        exitY = y;
                        exitRoot = root;
                    }
                    Check(Mathf.Approximately(river.water.HeightAt(chest.position), river.Height(chest.position)),
                        "Local water query missed the river");
                    wave = Mathf.Max(wave, Mathf.Abs(buoyancy.SurfaceHeight - river.water.SurfaceY));
                    // Judge against the destination draft. The pre-roll chest
                    // was floating freely at an unrelated phase of the waves.
                    float goal = exits == 2 ? rider.middle : -rider.proneDraftBL * controls.BodyLength;
                    Debug.Log($"[Pickup] {name} roll={exits} +{age / 50f:F2}s water={buoyancy.SurfaceHeight:F4} root={root:F4} chest={y:F4} goal={goal:F4} m");
                    float tolerance = .035f * controls.BodyLength;
                    Check(Mathf.Abs(root - exitRoot) < tolerance, $"Root shifted after roll {exits}: {exitRoot:F4} to {root:F4} m");
                    Check(Mathf.Abs(y - goal) < tolerance && Mathf.Abs(y - exitY) < tolerance,
                        $"Waterline mismatch at roll {exits}: exit={exitY:F4}, now={y:F4}, goal={goal:F4} m");
                }
                if (age < 50) return;
                if (exits == (name == "pickFlip" ? 3 : 2))
                {
                    if (raised) Check(wave > .001f, "Buoyancy stayed on the mean plane");
                    Debug.Log($"[Pickup] {name} PASS sampled wave={wave:F4} m");
                    EditorApplication.Exit(0);
                    return;
                }
                if (name == "pickFlip") keys.FlipDown = age == 50;
                else keys.Back = age < 55;
                if (age >= 55) released = -1;
            }
            new GameObject("Pickup test").AddComponent<MotionLabTick>().tick = Step;
            void Step()
            {
                if (Time.frameCount < 8) return;
                try
                {
                    Check(pickup && pickup.Count >= 5, "No pickup balls in the river.");
                    keys.Go = (cruise || slow) && (f is >= 61 and < 66 || cruise && f is >= 164 and < 169)
                        || sprint && f >= 275;
                    if (prone)
                    {
                        keys.Go = f is >= 61 and < 66 or >= 164 and < 169;
                        if (f == 243) Check(controls.Gears.Posture == Posture.Prone && !controls.Gears.Upright, "No prone entry");
                    }
                    int backTick = prone ? f - 235 : f;
                    keys.Back = lookout && backTick is >= 15 and < 19 or >= 25 and < 29;
                    // Holding Q slows the dolphin stroke. Swim inside the
                    // selection radius before aiming at the farthest ball.
                    keys.GrabHeld = f >= click - (sprint ? 14 : 50) && f <= click;
                    keys.ClickDown = f == click;
                    keys.ScreenPosition = camera.WorldToScreenPoint(keys.GrabHeld ? pickup.Position(choice)
                        : controls.SurfaceAimOrigin + Vector3.forward);
                    if (guard)
                    {
                        if (f == 20)
                        {
                            rock = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                            rock.transform.localScale = new Vector3(.2f,.25f,.2f);
                            rock.transform.position = .5f * (controls.transform.position + pickup.Position(choice));
                        }
                        if (f is 50 or 64)
                        {
                            Check(pickup.Preview && !pickup.Available(choice) && pickup.Available(1), "Blocked candidate highlighted");
                            keys.ClickDown = true;
                        }
                        // Clear line of sight, but the outside of the arc still touches the rock.
                        if (f == 56) rock.transform.position += new Vector3(-.20f, 0f, .12f);
                        if (f == 68)
                        {
                            Check(!controls.Gears.Selected && !pickup.Busy, "Click through rock selected the swimmer or ball");
                            rock.SetActive(false);
                        }
                        if (f == 75) keys.GrabHeld = false;
                        if (f == 76) Check(!pickup.Preview && !pickup.Busy, "Q release left markers active");
                        if (f == 78)
                        {
                            keys.ClickDown = true;
                            keys.ScreenPosition = new Vector2(30, 30);
                        }
                        if (f == 79) Check(!pickup.Busy && !controls.Gears.Selected, "Empty click triggered interaction");
                        if (f == 109)
                        {
                            Check(pickup.Busy, "No confirmed route");
                            rock.transform.position = .5f * (controls.transform.position + pickup.Position(choice));
                            rock.SetActive(true);
                        }
                        if (f == 118)
                        {
                            Check(!pickup.Busy && !controls.HasFloatBall, "Blocked approach retained the target");
                            rock.SetActive(false);
                        }
                        keys.Dive = f is >= 140 and < 145;
                        if (f >= 150) keys.GrabHeld = true;
                        if (f == 235) keys.ClickDown = true;
                        if (f >= 160) Check(controls.Gears.Underwater && !pickup.Preview && !pickup.Busy, "Underwater pickup");
                    }
                    if (f == click)
                    {
                        start = controls.transform.position;
                        head = OtterRig.FindActiveBone(controls.transform, OtterRig.Head);
                        headSkin = OtterRig.FollowingVertices(head).ConvertAll(head.InverseTransformPoint).ToArray();
                        if (sprint) Check(controls.Gears.Dolphin, "Sprint did not enter Dolphin");
                        if (lookout) Check(controls.Gears.Upright, "Not in lookout");
                        Check(pickup.Preview && pickup.Available(choice) && pickup.Hovered == choice, $"Selection failed for {choice}, gap {Vector3.Distance(controls.transform.position, pickup.Position(choice))}, gear {controls.Gears.Gear}");
                        if (name == "pick") Check(pickup.Available(1) && !pickup.Available(3), "Candidate filtering");
                    }
                    // Watch both joins, including the first strokes after returning control.
                    if (f >= click && f < click + 165)
                    {
                        Vector2 nose = camera.WorldToScreenPoint(contacts.muzzle.position);
                        Vector2 motion = nose - lastNose;
                        if (f > click + 1) noseDelta = Mathf.Max(noseDelta, (motion - lastMotion).magnitude);
                        lastMotion = motion;
                        lastNose = nose;
                        if (f > click)
                        {
                            chestStep = Mathf.Max(chestStep, Quaternion.Angle(chest.rotation, lastChest));
                            hipStep = Mathf.Max(hipStep, Quaternion.Angle(hip.rotation, lastHip));
                            headStep = Mathf.Max(headStep, Quaternion.Angle(head.rotation, lastHead));
                        }
                        lastChest = chest.rotation;
                        lastHip = hip.rotation;
                        lastHead = head.rotation;
                    }
                    if (pickup.Busy && !controls.HoldingBall)
                    {
                        approached = true;
                        Check(!pickup.Preview && pickup.TargetIndex == choice, "Wrong target or selection retained");
                        Check(Mathf.Abs(pickup.Position(choice).y - river.Height(pickup.Position(choice))) < .10f * controls.BodyLength, "Ball left water early");
                        // A successful palm catch can still have passed through the muzzle.
                        Vector3 centre = pickup.Position(choice);
                        float nearest = float.PositiveInfinity;
                        foreach (Vector3 vertex in headSkin)
                            nearest = Mathf.Min(nearest, (head.TransformPoint(vertex) - centre).sqrMagnitude);
                        float gap = Mathf.Sqrt(nearest) / controls.BodyLength - .082f;
                        if (gap < minClearance) { minClearance = gap; closestFrame = f; }
                    }
                    if (roundTrip)
                    {
                        CheckRolls();
                        f++;
                        return;
                    }
                    if (!guard && f == click + 185)
                    {
                        keys.GrabHeld = keys.ClickDown = true;
                        keys.ScreenPosition = camera.WorldToScreenPoint(pickup.Position(1));
                    }
                    if (!caught && controls.HoldingBall)
                    {
                        Check(f > click + 8 && pickup.TargetIndex == choice, "Instant or wrong catch");
                        if (name == "pick") Check(Vector3.Distance(start, controls.transform.position) > .65f, "No approach travel");
                        if (nearby) Check(f < click + 40, "Took more than one reach for the nearby ball");
                        caught = true;
                    }
                    if (lookout && f > click + 1)
                    {
                        if (nearby)
                        {
                            Check(controls.Gears.Upright, "Reachable ball caused a swim");
                            if (!caught) Check(Vector3.ProjectOnPlane(start-controls.transform.position,Vector3.up).magnitude < .025f, "Walked to reachable ball");
                        }
                        else Check(!controls.Gears.Upright && controls.Gears.Posture == (prone ? Posture.Prone : Posture.Supine),
                            "Distant ball must restore the previous swim posture");
                    }
                    if (f % 20 == 0) Debug.Log($"[Pickup] f={f} {controls.FloatBallStatus} target={pickup.TargetIndex} root={controls.transform.position:F2} ball={pickup.Position(choice):F2} yaw={controls.transform.eulerAngles.y:F1}");
                    if (video ? f%2 == 0 : f%25 == 0)
                    {
                        camera.Render();
                        var old = RenderTexture.active;
                        RenderTexture.active = target;
                        image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                        RenderTexture.active = old;
                        File.WriteAllBytes($"{output}/f{f:D4}.png",image.EncodeToPNG());
                    }
                    if (++f < click + (lookout ? 290 : 220)) return;
                    string turn = $"max degrees/frame chest={chestStep:F2} hip={hipStep:F2} head={headStep:F2} nose delta={noseDelta:F2} px/frame²";
                    Debug.Log($"[Pickup] {name} {turn}");
                    // At 50 Hz and 1152x648 a steady roll can turn quickly, but
                    // the projected muzzle should not reverse in a single frame.
                    if (name is "pickCruise" or "pickPort" or "pickBack" or "pickLeft")
                        Check(chestStep < 8f && hipStep < 8f && headStep < 10f && noseDelta < 3f, $"Discontinuous pickup. {turn}");
                    if (guard) Check(approached && !caught && !controls.HasFloatBall, "Occlusion cancellation failed");
                    else
                    {
                        Check(approached && caught && controls.HoldingBall && !pickup.Busy, "Missing approach, contact or recovery");
                        Check(minClearance >= -.012f, $"Muzzle intersected the ball by {-minClearance:F3} BL at {closestFrame}");
                        Check(controls.Gears.Gear == (sprint ? Gear.Sprint : cruise ? Gear.Cruise : slow ? Gear.Slow : Gear.Park), "Lost original gear");
                    }
                    Debug.Log($"[Pickup] {name} PASS head gap={minClearance:F3} BL at {closestFrame}");
                    EditorApplication.Exit(0);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[Pickup] {name} FAIL at {f}: {e}");
                    EditorApplication.Exit(1);
                }
            }
        }
    }
}
