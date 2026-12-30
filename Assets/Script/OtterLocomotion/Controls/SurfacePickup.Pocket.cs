using UnityEngine;

namespace OtterLocomotion
{
    public enum CatchKind { Generic, Acorn, Cone, Stick, Stone, Shell, Crab, Lobster, ClamMeat, CrabMeat, ShrimpMeat, FishMeat }
    public enum PocketMove { None, Stow, Mount, Take, Eat, Knock }
    public struct PocketInput
    {
        public bool left, right, stow, mount, eat, toChest;
        public bool grabPressed, cancelTap;
        public int slot; // 1..3, zero means no request
    }
    public interface IPocketInput
    {
        PocketInput PocketKeys { get; }
    }

    public sealed partial class SurfacePickup
    {
        // The pocket owns the original float identities, never duplicate views.
        public const int Capacity = 3;
        readonly int[] slots = { -1, -1, -1 };
        CatchKind[] kinds;
        bool[] attached;
        public CatchKind[] spawnKinds;
        public Transform mouthAnchor;
        Vector3 Mouth => mouthAnchor ? mouthAnchor.position : controls.MouthPoint;
        const float EatDuration = .72f, SavourDuration = .24f;
        const float MealDuration = EatDuration + SavourDuration;

        // Seconds from G. The head, paws, food and face share the same beats.
        // The final .24 s is a visual follow-through, free of input locks.
        internal readonly struct MealPose
        {
            public readonly float present, lift, pull, size, jaw, squint, nod, tilt, gather;
            // Leave room for both pads when the second bite disappears.
            public float GripSize => Mathf.Max(.67f, size);
            public MealPose(float t)
            {
                float Ease(float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
                float Beat(float a, float peak, float b) => Ease(a, peak) - Ease(peak, b);

                // A tentative nibble, a small retreat to regrip, then a bigger bite.
                gather = Ease(0f, .115f);
                present = Ease(.055f, .295f);
                lift = present - Ease(.545f, .704f);
                pull = Beat(0f, .09f, .23f) + Beat(.32f, .425f, .56f);
                size = (1f - .32f * Ease(.285f, .345f)) * (1f - Ease(.555f, .665f));
                jaw = Beat(.17f, .265f, .34f) + .52f * Beat(.335f, .39f, .45f)
                    + Beat(.45f, .545f, .625f) + .45f * Beat(.625f, .69f, .76f);
                squint = .36f * Beat(.25f, .33f, .43f) + Ease(.51f, .60f) - Ease(.755f, .875f);
                nod = 21f * (Ease(0f, .18f) - Ease(.668f, .805f))
                    + 7f * Beat(.18f, .30f, .42f) + 10f * Beat(.425f, .583f, .744f)
                    - 10f * Beat(.655f, .785f, .96f);
                tilt = 8f * Beat(0f, .17f, .48f) - 5f * Beat(.43f, .66f, .95f);
            }
        }

        internal MealPose Meal { get; private set; }
        float savourUntil;
        Vector3 foodScale;
        bool fromChest, stowAfterLift;
        bool LiftingChestItem => action == PocketMove.Take && fromChest;
        Transform bib;
        int mounted = -1, anvil = -1, actionItem = -1;
        bool walking, resolved;
        float startedMove, duration, messageUntil;
        Vector3 gripStart, fixedHit;
        PocketMove action;
        string message;
        public PocketMove Action => action;
        public bool ApproachingStrike => walking;
        public bool Acting => action != PocketMove.None;
        public int ChestItem => mounted;
        public Transform ChestMount => bib;
        public int HandItem => controls && controls.HoldingBall ? TargetIndex : -1;
        public int PocketItem(int slot) => slot >= 0 && slot < Capacity ? slots[slot] : -1;
        public string Notice => Time.time <= messageUntil ? message : null;
        public CatchKind KindOf(int i) => Valid(i) ? kinds[i] : CatchKind.Generic;
        public bool Attached(int i) => Valid(i) && attached[i];
        public bool Stored(int i) => i >= 0 && (slots[0] == i || slots[1] == i || slots[2] == i);
        public bool Packed(int i) => Stored(i) || i >= 0 && i == mounted;
        public bool Reserved(int i) => Packed(i) || i >= 0 && (TargetIndex == i || anvil == i && (walking || action == PocketMove.Knock));
        public static bool Meat(CatchKind k) => k >= CatchKind.ClamMeat && k <= CatchKind.FishMeat;
        public static bool Brittle(CatchKind k) => k == CatchKind.Shell || k == CatchKind.Crab || k == CatchKind.Lobster;
        public event System.Action<int, Vector3> Changed, Consumed, Struck;
        public event System.Action<int, Vector3, Vector3> ThrownContact;
        public event System.Action<int, Vector3> ThrownSplash;
        // Optional world adapter. The default supports ordinary solid colliders.
        public delegate bool HardPick(Ray ray, out Vector3 point);
        public HardPick FindHardSurface;
        bool Valid(int i) => kinds != null && i >= 0 && i < kinds.Length;
        public bool CanWithdraw => OnBack && !Busy && !InFlight;
        bool OnBack => AtSurface && controls.Gears.Posture == Posture.Supine && !controls.Gears.Upright
            && !rider.OnPostureManeuver && !controls.Gears.HasCruiseFlip;
        float Progress => Mathf.Clamp01((Time.time - startedMove) / Mathf.Max(.001f, duration));
        void InitPocket()
        {
            kinds = new CatchKind[balls.Length];
            attached = new bool[balls.Length];
            if (spawnKinds != null && spawnKinds.Length > 0)
            {
                System.Array.Copy(spawnKinds, kinds, Mathf.Min(kinds.Length, spawnKinds.Length));
                for (int i = 0; i < kinds.Length; i++) TintSample(i, default);
                Changed += TintSample;
            }
            bib = new GameObject("Chest cargo").transform;
            bib.SetParent(controls.ChestBone, false);
            bib.localPosition = controls.ChestBone.InverseTransformVector(controls.BodyLength *
                (-.19f * controls.ChestBone.up + .205f * controls.ChestBone.forward));
        }

        // The standalone playground uses inexpensive, colour-coded proxies.
        // Integrators that call Describe supply their own mesh and material.
        void TintSample(int i, Vector3 at)
        {
            var k = kinds[i];
            if (k == CatchKind.Generic) return;
            Color c = k == CatchKind.Stone ? new Color(.43f,.52f,.62f) :
                Meat(k) ? new Color(1f,.8f,.57f) : k == CatchKind.Shell ? new Color(1f,.46f,.65f) :
                Brittle(k) ? new Color(.9f,.22f,.12f) : new Color(.72f,.4f,.12f);
            var prop = new MaterialPropertyBlock();
            prop.SetColor("_BaseColor", c);
            prop.SetColor("_Color", c);
            balls[i].View.GetComponent<Renderer>().SetPropertyBlock(prop);
        }

        public void Describe(int index, CatchKind kind, bool fixedToRock = false)
        {
            if (!Valid(index) || Packed(index)) return;
            kinds[index] = kind;
            attached[index] = fixedToRock;
        }

        public bool ConsumeFloating(int index)
        {
            if (!Valid(index) || Reserved(index) || balls[index].Suspended || balls[index].Flying || !Meat(kinds[index])) return false;
            HideConsumed(index, balls[index].Position);
            return true;
        }

        void HideConsumed(int index, Vector3 at)
        {
            balls[index].PutAway();
            Consumed?.Invoke(index, at);
        }

        bool Hint(string text)
        {
            message = text;
            messageUntil = Time.time + 1.5f;
            return false;
        }

        int FreeSlot()
        {
            for (int i = 0; i < slots.Length; i++) if (slots[i] < 0) return i;
            return -1;
        }

        void ReleaseHand()
        {
            controls.ReleasePickup();
            TargetIndex = -1;
            CancelAim();
            draw = 0f;
        }

        void Pack(int id, int slot)
        {
            if (mounted == id) mounted = -1;
            if (HandItem == id) ReleaseHand();
            slots[slot] = id;
            balls[id].PutAway();
        }

        void Mount(int id)
        {
            if (HandItem == id) ReleaseHand();
            mounted = id;
            balls[id].PutAway();
            balls[id].FlyTo(bib.position);
            balls[id].SetVisible(true);
        }

        void Equip(int id, Vector3 source)
        {
            fromChest = id == mounted;
            if (fromChest) mounted = -1;
            TargetIndex = id;
            controls.SelectPickup(balls[id]);
            balls[id].Equip(source);
            gripStart = source;
            BeginMove(PocketMove.Take, id, .32f);
        }

        void BeginMove(PocketMove move, int id, float seconds)
        {
            CancelAim();
            actionItem = id;
            stowAfterLift = false;
            action = move;
            startedMove = Time.time;
            duration = seconds;
            resolved = false;
            message = null;
        }

        public bool Stow()
        {
            if (Busy || InFlight || !AtSurface) return false;
            int id = HandItem;
            if (id < 0) return Hint(mounted >= 0 ? "Press M to pick it up first" : "Nothing to store");
            if (FreeSlot() < 0) return Hint("Pocket full");
            BeginMove(PocketMove.Stow, id, .32f);
            return true;
        }

        public bool Withdraw(int slot, bool chest)
        {
            int id = PocketItem(slot);
            if (id < 0 || Busy || InFlight) return false;
            if (!OnBack) return Hint("Float on your back first");
            if (chest ? mounted >= 0 : HandItem >= 0) return Hint(chest ? "Chest occupied" : "Paws occupied");
            slots[slot] = -1;
            if (chest) Mount(id);
            else Equip(id, PocketPoint);
            return true;
        }

        public bool MoveChest()
        {
            if (Busy || InFlight) return false;
            if (!OnBack) return Hint("Float on your back first");
            if (HandItem < 0 && mounted >= 0) { Equip(mounted, bib.position); return true; }
            if (HandItem < 0 || mounted >= 0) return Hint("Free your paws or chest first");
            BeginMove(PocketMove.Mount, HandItem, .34f);
            return true;
        }

        public bool Eat()
        {
            if (Busy || InFlight || !AtSurface) return false;
            int food = Meat(KindOf(HandItem)) ? HandItem : mounted;
            if (!Meat(KindOf(food))) return Hint("Open the shell first");
            fromChest = food == mounted;
            if (fromChest)
            {
                if (HandItem >= 0) return Hint("Free your paws first");
                Equip(food, bib.position);
            }
            foodScale = balls[food].View.localScale;
            Meal = new MealPose(0f);
            BeginMove(PocketMove.Eat, food, EatDuration);
            return true;
        }

        Vector3 PocketPoint => bib.position + controls.BodyLength * (.14f * controls.ChestBone.right - .07f * controls.ChestBone.forward);
        Vector3 StrikeTarget => anvil == mounted && anvil >= 0 ? bib.position : anvil >= 0 ? balls[anvil].Position : fixedHit;

        internal float MealReach => fromChest ? Meal.gather : 1f;
        internal float MealTangent => fromChest ? 1f : Meal.gather;
        internal float MealRelease => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, SavourDuration, savourUntil - Time.time));
        internal Vector3 MoveGrip(Vector3 normal, bool paws = false)
        {
            if (!Acting) return normal;
            float u = Progress, length = controls.BodyLength;
            Vector3 up = controls.ChestBone.forward;
            float arc = length * .092f * Mathf.Sin(u * Mathf.PI);
            if (action == PocketMove.Eat)
            {
                // At full lift both paths coincide. On the way down both paws
                // return to the sternum while the last bite stays at the mouth.
                Vector3 start = fromChest && u < .5f ? bib.position : normal;
                float radius = balls[actionItem].Radius * (paws ? Meal.GripSize : Meal.size);
                Vector3 contact = Mouth + controls.BiteDirection * (.92f * radius);
                float lift = paws ? Meal.lift : Meal.present;
                float bow = 4f * lift * (1f - lift);
                return Vector3.Lerp(start, contact, lift)
                    + length * (up * (.034f * bow - .026f * Meal.pull)
                    - controls.ChestBone.up * (.021f * Meal.pull));
            }
            if (action == PocketMove.Take) return Vector3.Lerp(gripStart, normal, Screw.Ease(u)) + arc * up;
            if (action == PocketMove.Knock)
            {
                Vector3 p = resolved && anvil != mounted ? strikePoint : StrikeTarget;
                Vector3 contact = dockRock ? RockGrip(p)
                    : p + (normal - p).normalized * balls[actionItem].Radius * (anvil < 0 ? .93f : docking ? 1.96f : 1.68f);
                Vector3 raised = normal + length * (.11f * up + .052f * controls.ChestBone.up);
                if (docking)
                {
                    raised = Vector3.Lerp(normal, contact, .38f) + Vector3.up * ((standing ? .12f : .171f) * length);
                    if (standing) raised += controls.ChestBone.right * (.11f * length);
                    if (u < .32f) return Vector3.Lerp(normal, raised, Screw.Ease(u/.32f));
                    if (u < .54f) return Vector3.Lerp(raised, contact, Mathf.Pow((u-.32f)/.22f, 2));
                    if (u < .64f) return contact;
                    return Vector3.Lerp(contact, normal, Screw.Ease((u-.64f)/.36f)) + Vector3.up * arc;
                }
                if (u < .36f) return Vector3.Lerp(normal, raised, Screw.Ease(u / .36f));
                if (u < .59f) return Vector3.Lerp(raised, contact, Mathf.Pow((u - .36f) / .23f, 2f));
                return Vector3.Lerp(contact, normal, Screw.Ease((u - .59f) / .41f));
            }
            return Vector3.Lerp(normal, action == PocketMove.Mount ? bib.position : PocketPoint, Screw.Ease(u)) + up * arc;
        }

        void DropMount()
        {
            int id = mounted;
            mounted = -1;
            Vector3 p = body.position - transform.forward * (.55f * controls.BodyLength);
            balls[id].Suspended = false;
            balls[id].Land(Surface(p) + Vector3.up * balls[id].Radius);
            Hint("Pocket full - chest item floated free");
        }

        void ResetMeal()
        {
            if (action == PocketMove.Eat) balls[actionItem].View.localScale = foodScale;
            savourUntil = 0f;
            Meal = default;
        }

        void StepPocket()
        {
            if (action == PocketMove.Eat)
            {
                Meal = new MealPose(Time.time - startedMove);
                balls[actionItem].View.localScale = foodScale * Mathf.Max(.001f, Meal.size);
            }
            else if (savourUntil > 0f)
            {
                if (Time.time >= savourUntil) ResetMeal();
                else Meal = new MealPose(MealDuration - (savourUntil - Time.time));
            }
            if (mounted >= 0)
            {
                if (!OnBack)
                {
                    int slot = FreeSlot();
                    if (slot >= 0) Pack(mounted, slot); else DropMount();
                    if (action == PocketMove.Knock || walking && !docking) End();
                }
                else balls[mounted].FlyTo(bib.position);
            }
            if (!Acting) return;
            float u = Progress;
            if (action == PocketMove.Knock && !resolved && u >= .59f)
            {
                resolved = true;
                strikePoint = StrikeTarget;
                if (anvil == mounted && anvil >= 0 || CanStrike(StrikeTarget))
                    ResolveHit(actionItem, anvil, StrikeTarget);
                else Hint("Target moved away");
            }
            if (u < 1f) return;
            int id = actionItem;
            if (action == PocketMove.Mount && OnBack) Mount(id);
            if (action == PocketMove.Stow && FreeSlot() >= 0) Pack(id, FreeSlot());
            if (action == PocketMove.Eat)
            {
                balls[id].View.localScale = foodScale;
                savourUntil = startedMove + MealDuration;
                ReleaseHand();
                HideConsumed(id, Mouth);
                Hint("Ate " + kinds[id]);
            }
            bool store = LiftingChestItem && stowAfterLift && HandItem == id;
            ClearDock();
            action = PocketMove.None;
            anvil = -1;
            if (store) Stow();
        }

        bool CanPair(int a, int b)
        {
            if (a < 0) return false;
            if (b < 0) return Brittle(kinds[a]);
            if (a == b) return false;
            return Brittle(kinds[a]) && kinds[b] == CatchKind.Stone ||
                   Brittle(kinds[b]) && (kinds[a] == CatchKind.Stone || attached[b] && kinds[a] == CatchKind.Stick);
        }

        public bool ResolveHit(int tool, int other, Vector3 p)
        {
            if (!Valid(tool) || Stored(tool) || other >= 0 && (!Valid(other) || Stored(other)) || !CanPair(tool, other)) return false;
            int id = Brittle(kinds[tool]) ? tool : other;
            if (attached[id])
            {
                attached[id] = false;
                Vector3 outward = FallDirection != null ? FallDirection(id,p) : Vector3.Cross(Vector3.up, Flat(body.position - p).normalized);
                balls[id].Land(Surface(p + outward * (.46f * Size)) + Vector3.up * balls[id].Radius);
                Hint("Loose - gather or strike again");
            }
            else
            {
                kinds[id] = kinds[id] == CatchKind.Shell ? CatchKind.ClamMeat :
                    kinds[id] == CatchKind.Crab ? CatchKind.CrabMeat : CatchKind.ShrimpMeat;
                Hint("Opened - G to eat");
            }
            Changed?.Invoke(id, p);
            Struck?.Invoke(id, p);
            return true;
        }

        bool InReach(Vector3 p) => (controls.ChestBone.position - p).sqrMagnitude <= Mathf.Pow(.54f * controls.BodyLength, 2);
        int PairUnderPointer(Camera cam, Vector2 screen, bool aiming)
        {
            float best = Mathf.Pow(Mathf.Max(10f, cam.pixelHeight * (aiming ? .026f : .045f)), 2);
            int hit = -1;
            for (int i = 0; i < balls.Length; ++i)
            {
                if ((balls[i].Suspended && (aiming || i != mounted)) || !CanPair(HandItem, i)) continue;
                Vector3 pixel = cam.WorldToScreenPoint(balls[i].View.position);
                float d = ((Vector2)pixel - screen).sqrMagnitude;
                if (pixel.z > 0 && d < best) { hit = i; best = d; }
            }
            return hit;
        }

        // The oblique camera also sees the channel boundary high above
        // the water. Select the nearest usable surface, regardless of hit order.
        bool PickRock(Ray ray, float range, out Vector3 point, out RaycastHit rim)
        {
            point = default;
            rim = default;
            int count = gameObject.scene.GetPhysicsScene().Raycast(ray.origin, ray.direction, casts,
                range, controls.contactLayers, QueryTriggerInteraction.Ignore);
            if (count == casts.Length) return false;
            RaycastHit surface = default;
            for (int i = 0; i < count; ++i)
            {
                var hit = casts[i];
                if (hit.rigidbody == body || hit.collider.transform.IsChildOf(transform)
                    || Physics.GetIgnoreLayerCollision(gameObject.layer, hit.collider.gameObject.layer)
                    || Mathf.Abs(hit.point.y - water.HeightAt(hit.point)) > .55f * Size
                    || surface.collider && hit.distance >= surface.distance) continue;
                surface = hit;
            }
            if (!surface.collider) return false;
            // A click on the top of a rock projects inside its footprint.
            // Cast halfway up the exposed face, avoiding the top edge
            // and keeping room for the chest to rise with the next wave.
            point = surface.point;
            float level = water.HeightAt(point);
            Vector3 from = Flat(body.position) + Vector3.up * Mathf.Lerp(level, Mathf.Max(level, point.y), .5f);
            Vector3 run = Flat(point - from);
            if (!surface.collider.Raycast(new Ray(from, run), out rim, run.magnitude + .01f * Size)) return false;
            point = rim.point;
            return true;
        }

        bool PickStrike(Vector2 screen)
        {
            if (Busy || InFlight || !AtSurface || HandItem < 0 || !Target.Gathered) return false;
            var cam = controls.PointerCamera;
            if (!cam || !cam.pixelRect.Contains(screen)) return false;
            int hit = PairUnderPointer(cam, screen, false);
            Vector3 p = default;
            RaycastHit rim = default;
            if (hit < 0 && Brittle(kinds[HandItem]))
            {
                Ray ray = cam.ScreenPointToRay(screen);
                if ((FindHardSurface == null || !FindHardSurface(ray, out p))
                    && !PickRock(ray, cam.farClipPlane, out p, out rim))
                    return Hint("Aim at a rock or a stone");
            }
            else if (hit < 0) return Hint("Aim at a shell or crustacean");
            else p = balls[hit].View.position;
            return Knock(hit, p, rim);
        }

        public bool Knock(int index, Vector3 p) => Knock(index, p, default);

        bool Knock(int index, Vector3 p, RaycastHit rim)
        {
            if (Busy || InFlight || !AtSurface || HandItem < 0 || !Target.Gathered || rider.OnPostureManeuver ||
                index >= 0 && (!Valid(index) || balls[index].Suspended && index != mounted) || !CanPair(HandItem,index)) return false;
            if (index >= 0) p = balls[index].View.position;
            if (Flat(p - body.position).sqrMagnitude > radius * radius) return Hint("Swim closer");
            anvil = index;
            fixedHit = p;
            if (index != mounted || index < 0)
            {
                if (LedgeAt(index, p, out var normal) || controls.Gears.Upright || index < 0 || Attached(index)
                    || p.y - water.HeightAt(p) > .21f * Size)
                {
                    if (rim.collider) normal = Flat(rim.normal).normalized;
                    if (DockPlan(p, normal, false, true, rock: rim.collider)) return true;
                    anvil = -1;
                    return Hint("No safe approach");
                }
            }
            if (index >= 0 && index == mounted || InReach(p)) { StartStrike(); return true; }
            // Use the regular stroke solver while retaining the held tool.
            var entry = body.rotation * Vector3.forward;
            float side = Mathf.Sign(Vector3.SignedAngle(entry, Flat(p - body.position), Vector3.up));
            if (!StrikeLane(p, entry, side) && !StrikeLane(p, entry, -side) && !StrikeLane(p, entry, 0f))
            {
                anvil = -1;
                return Hint("Path blocked");
            }
            drift = Vector3.zero;
            Draft = body.position.y - water.HeightAt(body.position);
            CancelAim();
            controls.SelectPickup(Target);
            initialBall = Flat(p);
            Heading = fromHeading = entry;
            elapsed = lastRoll = Roll = 0f;
            walking = true;
            phase = Phase.Approach;
            return true;
        }

        bool StrikeLane(Vector3 p, Vector3 entry, float side)
        {
            route = new PickupRoute(Flat(body.position), Flat(p), entry, Pace, controls.BodyLength,
                controls.Gears.Posture == Posture.Prone, true, rider.AppliedBend, hand: side, striking: true);
            arc = route.approach;
            Vector3 prev = Flat(body.position);
            for (int j = 1; j <= 12; j++)
            {
                var next = arc.At(j / 12f);
                if (!Clear(prev, next, .52f * controls.RibbonLength)) return false;
                prev = next;
            }
            return Clear(prev, p, Target.Radius);
        }

        void StartStrike()
        {
            walking = false;
            phase = Phase.Free;
            lastRoll = Roll = Speed = Dip = Paddle = focus = lastFocus = 0f;
            strikePoint = StrikeTarget;
            BeginMove(PocketMove.Knock, HandItem, docking ? .71f : .52f);
        }

        // A tap is only known on release. The first press must never delay
        // picking or throwing, even if a second press becomes a long hold.
        const float TapLimit = .20f, TapGap = .32f;
        float pressedTime, releasedTime;
        int tapping = -1, firstTap = -1;
        bool wasDown;

        void ResetTaps()
        {
            tapping = firstTap = -1;
            wasDown = false;
        }

        bool DoubleGrab(bool held, bool pressed, bool cancel)
        {
            float now = Time.time;
            int item = HandItem;
            bool down = pressed || (held && !wasDown);
            wasDown = held;
            // A player can start tapping as the paws return from a hit.
            // A chest lift can also accept both taps before the paws settle.
            bool recovering = (action == PocketMove.Knock && resolved) || LiftingChestItem;
            if (cancel || item < 0 || (Busy && !recovering) || InFlight || !AtSurface || AimPose != ThrowPose.None)
            {
                tapping = firstTap = -1;
                return false;
            }
            if (down)
            {
                if (now - releasedTime > TapGap) firstTap = -1;
                tapping = item;
                pressedTime = now;
            }
            if (tapping < 0) return false;
            if (item != tapping || now - pressedTime > TapLimit)
            {
                tapping = firstTap = -1;
                return false;
            }
            if (held) return false;
            tapping = -1;
            if (firstTap == item)
            {
                firstTap = -1;
                return true;
            }
            firstTap = item;
            releasedTime = now;
            return false;
        }

        // Keep the existing short grace period for a strike. Starting a
        // gather or pressing the wind button during it cancels the strike.
        bool pending;
        Vector2 pendingScreen;
        float pendingUntil;
        internal bool ReadItems(PocketInput keys, Vector2 pointer, bool selecting, bool click)
        {
            if (balls == null) return false;
            bool other = keys.cancelTap || click || keys.left || keys.right || keys.stow || keys.mount || keys.eat || keys.slot != 0;
            if (selecting || keys.right || keys.cancelTap || Busy || InFlight || HandItem < 0 ||
                keys.stow || keys.mount || keys.eat || keys.slot != 0)
                pending = false;
            if (DoubleGrab(selecting, keys.grabPressed, other))
            {
                // M can be followed immediately by two taps. Finish the lift
                // before starting a separate hand-to-pocket motion.
                if (LiftingChestItem) stowAfterLift = true;
                else Stow();
                return true;
            }
            if (keys.right && keys.left) return true;
            if (selecting) return false;
            if (pending && Time.time >= pendingUntil)
            {
                pending = false;
                PickStrike(pendingScreen);
                return true;
            }
            if (keys.stow) { Stow(); return true; }
            if (keys.mount) { MoveChest(); return true; }
            if (keys.eat) { Eat(); return true; }
            if (keys.slot > 0) { Withdraw(keys.slot - 1, keys.toChest); return true; }
            if (keys.left && HandItem >= 0)
            {
                pending = true;
                pendingScreen = pointer;
                pendingUntil = Time.time + .072f;
                return true;
            }
            return false;
        }

        internal static PocketInput NativeKeys()
        {
            return new PocketInput {
                left = Input.GetMouseButtonDown(0), right = Input.GetMouseButton(1),
                mount = Input.GetKeyDown(KeyCode.M), eat = Input.GetKeyDown(KeyCode.G),
                slot = Input.GetKeyDown(KeyCode.Alpha1) ? 1 : Input.GetKeyDown(KeyCode.Alpha2) ? 2 : Input.GetKeyDown(KeyCode.Alpha3) ? 3 : 0,
                toChest = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)
            };
        }
    }
}
