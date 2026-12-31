using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtterLocomotion
{
    /// <summary>
    /// The player's controls (行动操作): the gestures (ControlGestures) of the go, back and dive keys shift the gears
    /// (GearMachine), which set the gait, heading and speed the brain swims to; a jump, each shift, picking the otter
    /// up or letting it go, the dives and the duck dive's kick go out as Control events. The go key picks it up and
    /// shifts up, held cruising it sprints, and the jump key jumps while it is held in the dolphin wave; the back key shifts down and, parked,
    /// lets it go. A double tap enters lookout, and a hold brakes to a stop and lets it go. The mouse points along the water plane in the ribbon
    /// view (or through the old back-height ring in other views). The dive key sends it under along its way through the depth (DivePath),
    /// deeper while held, and a tap under water brings it back up; both feet kick as the duck dive's hips go over.
    /// Turns the body toward the heading at the brain's yaw rate target (through a maneuver PathRider turns it to face
    /// its way instead, as far as it lies along it, and after one lets it speed up into that turn only so fast) and
    /// brakes it while the back key is held.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public class OtterControls : MonoBehaviour
    {
        /// <summary>Stands in for the mouse and keys (scripted playback, tests): the go, back and dive keys, and the pointer's screen position in pixels.</summary>
        public interface IRibbonInput
        {
            bool Project(Vector2 screen, Vector3 origin, out Vector3 point, out bool idle);
        }

        public interface IInput
        {
            bool Go { get; }
            bool Back { get; }
            bool Dive { get; }
            Vector2 ScreenPosition { get; }
        }

        /// <summary>Optional edge reports for scripted input that reproduces a physical keyboard re-press.</summary>
        public interface IKeyDownInput
        {
            bool GoDown { get; }
            bool BackDown { get; }
            bool DiveDown { get; }
        }

        /// <summary>Optional dedicated jump-key edge for scripted input.</summary>
        public interface IJumpInput
        {
            bool JumpDown { get; }
        }

        /// <summary>Optional cruise flip-key edge for scripted input.</summary>
        public interface IFlipInput
        {
            bool FlipDown { get; }
        }

        public interface IBallInput
        {
            bool GrabDown { get; }
            bool ThrowDown { get; }
        }

        public interface IPickupInput
        {
            bool GrabHeld { get; }
            bool ClickDown { get; }
        }

        [Tooltip("Picks the otter up, shifts up, and held cruising sprints into the dolphin wave.")]
        public KeyCode goKey = KeyCode.W;
        [Tooltip("While the go key is held in the dolphin wave, presses once to jump.")]
        public KeyCode jumpKey = KeyCode.E;
        [Tooltip("Rolls over once without shifting out of Cruise.")]
        public KeyCode flipKey = KeyCode.F;
        [Tooltip("At the surface, tap to shift down or hold to stop. Ignored from dive entry until fully surfaced.")]
        public KeyCode backKey = KeyCode.S;
        [Tooltip("Sends the otter under (a duck dive); held, it swims deeper and let go keeps its depth; tapped under water, it comes back up.")]
        public KeyCode diveKey = KeyCode.Space;
        [Tooltip("The camera the pointer is read through. Empty: the one drawn last onto the screen, which is what the player sees (not necessarily the main camera).")]
        public Camera inputCamera;
        public OtterLocomotionBrain brain;
        public StrokePropulsion strokes;
        [Tooltip("The ring round the otter, from the middle of its back (body lengths): picked up, the pointer guides it from outside it, and inside it points nowhere.")]
        public float ringRadiusBL = 0.6f;
        [Tooltip("Once inside the ring, how far past it the pointer has to go to guide again, as a share of its radius: the ring goes with the body as it turns, drifts and stands up, which would flick a pointer resting at its edge in and out.")]
        public float ringMargin = 0.15f;
        public Gear initialGear = Gear.Park;
        public GestureSettings gestures = new GestureSettings();
        public GearSettings gears = new GearSettings();
        public DiveSettings dive = new DiveSettings();

        [Header("Dolphin jump")]
        public DolphinJumpSettings dolphinJump = new DolphinJumpSettings();

        [Header("Forepaws")]
        [Tooltip("Extra curvature (1/BL) at a fully effective wet outside-paw sweep. Zero removes its turning gain.")]
        [Range(0f, 1.8f)] public float forepawTurnGain = 0.95f;
        [Tooltip("Surface Dolphin: heading error (degrees) needed to start a forepaw sweep. It releases 10 degrees below this.")]
        [Range(10f, 120f)] public float dolphinPaddleFrom = 35f;
        public bool floatBallDemo;
        [Tooltip("Reference the ball material explicitly. URP only supplies its default material in the editor.")]
        public Material floatBallMaterial;
        public KeyCode grabKey = KeyCode.Q;

        [Header("Body")]
        [Tooltip("Block only motion into solid colliders on these layers. Select Nothing to disable.")]
        public LayerMask contactLayers;
        [Tooltip("Time for the body's turning to follow the brain's yaw rate target (s).")]
        public float turnResponse = 0.1f;
        [Tooltip("Deceleration while the back key is held (body lengths/s^2).")]
        public float brakeBL = 4f;

        [Header("Debug")]
        public bool logEvents = true;

        public IInput InputOverride { get; set; }
        public GearMachine Gears => machine;
        /// <summary>The way the body swims through the depth, stepped each frame after the gears.</summary>
        public DivePath DivePath => divePath;
        /// <summary>Kicks, jumps, gear shifts, picking up and letting go, as they happen.</summary>
        public event Action<ControlEvent> Control;
        public event Action<Gesture> Gestured;
        /// <summary>The pointer at PointerY, and whether it is on the otter (inside the ring, or not yet ringMargin past it since), this frame.</summary>
        public Vector3 PointerPoint { get; private set; }
        public bool PointerOverOtter { get; private set; }
        internal bool TryIdlePointer(out Vector3 point)
        {
            point = PointerPoint;
            return idlePointerValid;
        }

        public bool GoHeld { get; private set; }
        public bool BackHeld { get; private set; }
        public bool DiveHeld { get; private set; }
        internal bool SwimCurveActive { get; private set; }
        internal float SwimCurveBankDeg { get; private set; }
        internal float SwimCurveDip { get; private set; }
        internal float SwimCurveDipRate { get; private set; }
        internal float SwimCurveYawRate { get; private set; }
        internal float SwimCurveBaseYawRate { get; private set; }
        internal bool FollowingCurve => SwimCurveActive && isActiveAndEnabled && rider != null
            && rider.isActiveAndEnabled && !rider.JumpActive && !rider.Maneuvering;
        // Both follow a chord, but only the belly-down ribbon owns draft, fluke and the prone paw pose.
        private bool backstroke;
        private bool pickupNeedsHandoff;
        internal bool RibbonSteering => FollowingCurve && !backstroke;
        public bool BackstrokeSteering => FollowingCurve && backstroke;
        internal float RibbonDolphinDrive => RibbonSteering ? ribbonHandoff.Drive : 0f;
        internal float RibbonPaceDrive => RibbonSteering ? ribbonHandoff.PaceDrive : 0f;
        internal float RibbonDolphinDriveShown => RibbonSteering
            ? Mathf.Lerp(beforeDrive, ribbonHandoff.Drive, SwimRenderProgress) : 0f;
        internal float RibbonDolphinRate => ribbonHandoff.Rate;
        internal float RibbonEntryProgress => ribbonHandoff.EntryProgress;
        internal float RibbonEntryShown => Mathf.Lerp(beforeEntry, ribbonHandoff.Entry, SwimRenderProgress);
        internal int RibbonEntryId { get; private set; }
        internal float RibbonTurnPaddle => RibbonSteering && !PawsBusy ? swimPaddle : 0f;
        internal float RibbonSteeringError => RibbonSteering ? swimError : 0f;
        internal Vector3 RibbonTangent => swimStepChord.normalized;
        internal Vector3 SurfaceAim => swimAim;
        internal bool SurfaceProneCruise => RibbonSteering && machine.Gear == Gear.Cruise
            && !machine.Underwater && brain != null && !brain.Posture.IsFlipping;
        internal float SteeringFin
        {
            get
            {
                if (PawsBusy) return 0f;
                float error = RibbonSteeringError;
                return -Mathf.Sign(error) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 30f, Mathf.Abs(error)));
            }
        }
        public bool HoldingBall => ball?.Held == true;
        internal bool PawsBusy => HoldingBall || ball?.Reaching == true;
        internal bool SwimmingToBall => pickup && pickup.Swimming;
        internal float PickupRoll => pickup && pickup.Docking ? pickup.DockRoll : SwimmingToBall ? pickup.ShownRoll : ball?.Roll ?? 0f;
        internal SurfacePickup Pickup => pickup;
        // Only the standalone single-ball demo needs a higher Dolphin crest
        // for its throw. A catch never changes the swimmer's surface draft.
        internal float DemoThrowLift => floatBallDemo && !pickup
            ? .17f * BodyLength * Mathf.SmoothStep(0f, 1f, pawLoad) : 0f;
        public bool HasFloatBall => ball != null;
        // Both the playground and the illustrated river frame the same eased rise.
        public const float DefaultLookoutZoom = 1.42f;
        public float LookoutViewScale(float fullWidth = DefaultLookoutZoom) =>
            Mathf.Lerp(1f, fullWidth, LookoutWeight);

        internal float LookoutWeight => periscope && periscope.isActiveAndEnabled ? periscope.Weight : 0f;
        public bool CanThrowBall => pickup ? pickup.ThrowReady : ball?.Gathered == true && water != null && GripCentre.y > water.SurfaceY;
        public Vector3 FloatBallPosition => HoldingBall ? ball.CarriedPosition(GripCentre, chest.rotation) : ball?.Position ?? Vector3.zero;
        public string FloatBallStatus => pickup ? pickup.Status : !HoldingBall ? ball?.Status : !ball.Gathered ? "Drawing ball to chest"
            : CanThrowBall ? "Holding ball | LMB: throw" : "Holding ball | lift paws above water to throw";
        public float LastBallThrowSpeed => pickup ? pickup.LastSpeed : ball?.ThrowSpeed ?? 0f;
        public float LastBallThrowDistance => pickup ? pickup.LastRange : ball?.ThrowDistance ?? 0f;
        public float DolphinTurnRadiusBL => SwimCurveActive && Mathf.Abs(swimCurve.CurvatureBL) > 0.035f
            ? 1f / Mathf.Abs(swimCurve.CurvatureBL) : float.PositiveInfinity;
        public float DolphinBank => SwimCurveActive ? SwimCurveShownBank : 0f;
        internal float SwimCurveShownDip => SwimCurveActive
            ? Mathf.Lerp(beforeDip, SwimCurveDip, ShownFraction) : SwimCurveDip;
        internal float SwimCurveShownBank => SwimCurveActive
            ? Mathf.Lerp(beforeSwimStep.BankDeg, SwimCurveBankDeg, ShownFraction) : SwimCurveBankDeg;
        internal static float SwimRenderProgress => Mathf.Clamp01((Time.time - Time.fixedTime) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
        private bool CanSteerRibbon => isActiveAndEnabled && body != null && !body.isKinematic && water != null
            && rider != null && rider.isActiveAndEnabled && !rider.JumpActive && !rider.Maneuvering
            && !machine.Braking;
        internal bool CanSteerDolphinSwim => CanSteerRibbon && (machine.Gait == Gait.Dolphin
            || machine.DolphinTurnover && SwimCurveActive && rider.WaitingForDolphinTurnover);
        internal bool CanSteerProneSwim => CanSteerRibbon && machine.Posture == Posture.Prone
            && (divePath.ChangingDepth || machine.Selected && machine.Gear >= Gear.Cruise && machine.Gait == Gait.ProneTogether)
            && brain != null && brain.Posture.Current == Posture.Prone
            && (!brain.Posture.IsFlipping || SwimCurveActive || rider.CanJoinProneRibbon);
        private bool CanSteerBackstroke => CanSteerRibbon && machine.Selected && machine.Gait == Gait.SupineAlternate
            && !divePath.DivingOrSurfacing && brain != null
            && brain.Posture.Current == Posture.Supine && !brain.Posture.IsFlipping;
        /// <summary>The camera the pointer is read through: inputCamera, or the one drawn last onto the screen.</summary>
        public Camera PointerCamera
        {
            get
            {
                if (inputCamera != null) return inputCamera;
                if (screenCamera == null || !screenCamera.isActiveAndEnabled)
                {
                    screenCamera = null;
                    foreach (var c in Camera.allCameras)
                        if (c.targetTexture == null && (screenCamera == null || c.depth > screenCamera.depth)) screenCamera = c;
                }
                return screenCamera;
            }
        }
        internal OtterCamera RibbonPointerCamera
        {
            get
            {
                var cam = PointerCamera;
                return cam != null && cam.TryGetComponent(out OtterCamera follow)
                    && follow.isActiveAndEnabled && follow.ribbonView ? follow : null;
            }
        }
        /// <summary>
        /// The level the pointer is read on, and the ring and guide drawn: through the middle of the otter's back, where
        /// it is seen. It rides well above the water, and under a camera looking down at a slant a press on its back
        /// would land on the water beside it.
        /// </summary>
        public float PointerY => transform.position.y + backHeight;
        /// <summary>The middle of its back, at the pointer's level: the ring's centre.</summary>
        public Vector3 GrabPoint => chest != null && hip != null
            ? Flat(0.5f * (chest.position + hip.position)) + Vector3.up * PointerY
            : Flat(transform.position) + Vector3.up * PointerY;
        public float RingRadius => ringRadiusBL * BodyLength;
        /// <summary>The head, at the pointer's level: where the guide is seen from.</summary>
        public Vector3 HeadPoint => (head != null ? Flat(head.position) : Flat(transform.position + transform.forward * (0.4f * BodyLength))) + Vector3.up * PointerY;
        public float BodyLength =>
            brain != null && brain.BodyLength > 0f ? brain.BodyLength : brain != null ? brain.fallbackBodyLength : 0.4f;
        public float RibbonLength => brain != null && brain.RibbonLength > 0f ? brain.RibbonLength : BodyLength;
        /// <summary>The rendered surface path origin at the pointer's height, independent of head IK.</summary>
        public Vector3 SurfaceAimOrigin => Flat(transform.position) + Vector3.up * PointerY;

        private readonly ControlGestures input = new ControlGestures();
        private readonly GearMachine machine = new GearMachine();
        private readonly DivePath divePath = new DivePath();
        private bool depthOwnedByManeuver;
        private readonly List<Gesture> gestureList = new List<Gesture>();
        private readonly List<ControlEvent> events = new List<ControlEvent>();
        private Rigidbody body;
        private Water water;
        // Spatial progress belongs to the through-water stroke. Neither a
        // drifting hull nor an opposing current that cancels its ground speed
        // can supply a heading. Integrate completed physics strokes once, then
        // interpolate the current one on the same clock as the Rigidbody.
        private double strokeDistance;
        private Vector3 entrySlip;
        private float StrokeReached(Vector3 position)
        {
            float length = swimStepChord.magnitude;
            if (length <= 1e-6f) return 0f;
            Vector3 correction = Flat(position - swimStepOrigin) - groundChord;
            return Mathf.Clamp(length + Vector3.Dot(correction, swimStepChord) / length, 0f, length);
        }

        internal float ReachedStroke => FollowingCurve ? StrokeReached(body.position) : 0f;
        internal double ShownStroke => strokeDistance + ReachedStroke * DisplayPhase;
        private HullFlow flow;
        internal float ShearRate => flow.TurnRate;
        internal Vector3 WaterVelocity => water && body && !(rider && rider.JumpActive)
            ? flow.Drift : Vector3.zero;
        private Vector3 previousCurrent, groundChord;
        private PathRider rider;
        private Periscope periscope;
        private Camera screenCamera;
        private Transform head, chest, hip;
        private float backHeight;
        private Vector3 lastPosition;
        private DolphinSwimCurve swimCurve, beforeSwimStep;
        private SwimTrajectoryHandoff ribbonHandoff;
        private Vector3 swimStepOrigin, swimStepChord, swimStepAim, swimAim;
        private float swimDrivePace, swimStepBL, swimStepRoomBL, projectedLoss;
        private float entryDip, entryDipRate, entryYaw, beforeDip, beforeDrive, beforeEntry;
        private float swimPaddle, swimError, pawLoad;
        private ForepawTurn swimStepSteering;
        private Collider[] contacts = new Collider[8];
        private (Vector3 normal, float clearance)[] walls = new (Vector3, float)[8];
        private float ContactBand => .18f * RibbonLength;
        private int contactCount;
        internal bool Blocked { get; private set; }
        private bool swimPointerValid, idlePointerValid, swimPaddling;
        private bool aimingRibbon;
        private float pointerYaw, pointerRate;
        internal float RibbonDeadZone(int pixelHeight) => (aimingRibbon ? .018f : .029f) * pixelHeight;

        // Each camera projects its own screen anchor onto the horizontal plane.
        // One angular response drives both rigs, leaving raw pickup pixels intact.
        private Vector3 SteerRibbon(Vector3 point, bool idle)
        {
            Vector3 delta = Flat(point - SurfaceAimOrigin);
            if (idle || delta.sqrMagnitude < 1e-10f)
            {
                aimingRibbon = false;
                return SurfaceAimOrigin;
            }
            if (!aimingRibbon)
            {
                pointerRate = 0f;
                pointerYaw = transform.eulerAngles.y;
                aimingRibbon = true;
            }
            float target = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            pointerYaw = Mathf.SmoothDampAngle(pointerYaw, target, ref pointerRate, .135f, 470f, Time.deltaTime);
            return SurfaceAimOrigin + Quaternion.Euler(0f, pointerYaw, 0f) * Vector3.forward * delta.magnitude;
        }
        private LimbStrokeAnimator limbs;
        private OtterFloatBall ball;
        private SurfacePickup pickup;
        private NeckLook neck;
        private float gripSlide;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (body != null)
            {
                // held at its height until Buoyancy floats it; no pitching or rolling of the physics body
                body.useGravity = false;
                body.constraints = (body.constraints | RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ)
                                   & ~RigidbodyConstraints.FreezeRotationY;
            }
        }

        // on Start: when added while the scene loads, the skin is not posed yet, and the brain may come after this
        private void Start()
        {
            if (brain == null) brain = GetComponent<OtterLocomotionBrain>();
            if (strokes == null) strokes = GetComponent<StrokePropulsion>();
            rider = GetComponent<PathRider>();
            water = FindFirstObjectByType<Water>();
            head = OtterRig.FindActiveBone(transform, OtterRig.Head);
            chest = OtterRig.FindActiveBone(transform, OtterRig.Chest);
            hip = OtterRig.FindActiveBone(transform, OtterRig.Hip);
            limbs = GetComponent<LimbStrokeAnimator>();
            neck = GetComponent<NeckLook>();
            periscope = GetComponent<Periscope>();
            // once, at rest: the pointer's level should not bob with the strokes
            backHeight = chest != null && hip != null ? 0.5f * (chest.position.y + hip.position.y) - transform.position.y : 0f;
            pickup = GetComponent<SurfacePickup>();
            if (pickup) machine.PermitMotion = pickup.PermitMotion;
            if (pickup && water && chest) pickup.Initialize(this, water, body, rider);
            else if (floatBallDemo && water != null && chest != null)
                ball = new OtterFloatBall(chest.position + (.015f * chest.up + .248f * chest.forward
                    + .245f * transform.right + .08f * transform.forward) * BodyLength,
                    water.SurfaceY, BodyLength, floatBallMaterial);
        }

        private void OnEnable()
        {
            if (body == null) return;
            SwimCurveActive = false;
            pickupNeedsHandoff = false;
            Blocked = false;
            flow = default;
            strokeDistance = 0;
            previousCurrent = Vector3.zero;
            SwimCurveDip = SwimCurveDipRate = SwimCurveBankDeg = SwimCurveYawRate = 0f;
            ribbonHandoff = default;
            swimPaddle = pawLoad = gripSlide = 0f;
            ball?.SetVisible(true);
            if (pickup) pickup.SetVisible(true);
            input.Reset();
            divePath.Reset();
            depthOwnedByManeuver = false;
            machine.Reset(Body(), initialGear);
            PointerPoint = body.position + transform.forward;
            lastPosition = body.position;
        }

        private void OnDisable()
        {
            aimingRibbon = false;
            ball?.CancelReach();
            ball?.SetVisible(false);
            if (pickup) pickup.SetVisible(false);
        }
        private void OnDestroy()
        {
            if (!pickup) ball?.DestroyView();
        }
        private void LateUpdate()
        {
            gripSlide = HoldingBall && !(pickup && pickup.Acting) && head && neck && neck.isActiveAndEnabled
                ? FitGrip(neck.HeadSurface) : 0f;
            DrawFloatBall();
        }
        internal void DrawFloatBall() => ball?.Draw(FloatBallPosition);

        private void Update()
        {
            if (body == null) return;
            Vector2 screen;
            bool goDown = false, backDown = false, diveDown = false, jumpDown = false, flipDown = false;
            bool grabDown = false, grabHeld = false, click = false;
            if (InputOverride != null)
            {
                GoHeld = InputOverride.Go;
                BackHeld = InputOverride.Back;
                DiveHeld = InputOverride.Dive;
                if (InputOverride is IKeyDownInput edges)
                {
                    goDown = edges.GoDown;
                    backDown = edges.BackDown;
                    diveDown = edges.DiveDown;
                }
                if (InputOverride is IJumpInput jump) jumpDown = jump.JumpDown;
                if (InputOverride is IFlipInput flip) flipDown = flip.FlipDown;
                if (InputOverride is IBallInput ballInput)
                {
                    grabDown = ballInput.GrabDown;
                    click = ballInput.ThrowDown;
                }
                if (InputOverride is IPickupInput selection)
                {
                    grabHeld = selection.GrabHeld;
                    click = selection.ClickDown;
                }
                screen = InputOverride.ScreenPosition;
            }
            else
            {
                GoHeld = Input.GetKey(goKey);
                BackHeld = Input.GetKey(backKey);
                DiveHeld = Input.GetKey(diveKey);
                goDown = Input.GetKeyDown(goKey);
                backDown = Input.GetKeyDown(backKey);
                diveDown = Input.GetKeyDown(diveKey);
                jumpDown = Input.GetKeyDown(jumpKey);
                flipDown = Input.GetKeyDown(flipKey);
                grabDown = Input.GetKeyDown(grabKey);
                grabHeld = Application.isFocused && Input.GetKey(grabKey);
                click = Input.GetMouseButtonDown(0);
                screen = Input.mousePosition;
            }
            OtterCamera ribbon = InputOverride == null ? RibbonPointerCamera : null;
            // Q only owns the pointer during an accepted interaction. Underwater,
            // during flight and while waiting for a key release, keep steering.
            if (pickup && pickup.isActiveAndEnabled)
            {
                var cmd = InputOverride is IPocketInput adapter ? adapter.PocketKeys :
                    InputOverride == null && Application.isFocused ? SurfacePickup.NativeKeys() : default;
                cmd.grabPressed |= grabDown;
                cmd.cancelTap |= !Application.isBatchMode && !Application.isFocused;
                if (pickup.ReadItems(cmd, screen, grabHeld, click)) click = false;
            }
            bool interacting = pickup && pickup.isActiveAndEnabled && pickup.WantsPointer(grabHeld);
            bool pointerClaimed = interacting || pickup && pickup.Busy;
            bool ribbonIdle = false;
            Vector3 point = default;
            // Keep scripted projections on the documented back-height plane.
            var projection = InputOverride as IRibbonInput;
            swimPointerValid = projection != null
                ? projection.Project(screen, SurfaceAimOrigin, out point, out ribbonIdle)
                : ribbon != null
                ? Application.isFocused && ribbon.TryRibbonPointer(screen, SurfaceAimOrigin, RibbonDeadZone(PointerCamera.pixelHeight), out point, out ribbonIdle)
                : TryPointerPoint(screen, out point);
            if (projection != null || ribbon != null)
                point = SteerRibbon(point, !swimPointerValid || ribbonIdle || pointerClaimed);
            else aimingRibbon = false;
            idlePointerValid = false;
            if (swimPointerValid)
            {
                PointerPoint = point;
                var view = PointerCamera;
                idlePointerValid = (InputOverride != null || Application.isFocused) && view != null && view.pixelRect.Contains(screen);
            }
            PointerOverOtter = projection != null || ribbon != null ? !swimPointerValid || ribbonIdle : OverOtter(PointerPoint);
            swimAim = projection != null || ribbon != null ? (PointerOverOtter ? Vector3.zero : Flat(point - SurfaceAimOrigin).normalized) : SurfacePointerAim();

            gestureList.Clear();
            events.Clear();
            if (pointerClaimed)
            {
                // Selection and throw aim use the pointer without steering the swimmer.
                swimAim = Vector3.zero;
                PointerOverOtter = true;
                idlePointerValid = false;
            }
            else if (ribbon != null && click && swimPointerValid && !HoldingBall) machine.Select(Time.time, events);
            input.Step(gestures, Time.time, GoHeld, BackHeld, DiveHeld, gestureList, goDown, backDown, diveDown);
            // On the surface ribbon a drag across the selection ring still gives a direction.
            bool pointerIdle = CanSteerDolphinSwim || CanSteerProneSwim || CanSteerBackstroke ? swimAim == Vector3.zero : PointerOverOtter;
            if (SwimmingToBall || pickup && pickup.Treading)
            {
                PointerPoint = SurfaceAimOrigin + pickup.Heading * (2.5f * BodyLength);
                pointerIdle = false;
            }
            if (pickup && pickup.isActiveAndEnabled)
            {
                if (jumpDown || flipDown && (!machine.Selected || machine.Gear != Gear.Cruise))
                    pickup.OtherInput(false);
                foreach (var gesture in gestureList)
                {
                    if (gesture.kind == GestureKind.BackPress) pickup.OtherInput(true);
                    if (gesture.kind == GestureKind.BackHoldBegin) pickup.OtherInput(false);
                }
                var saved = pickup.ResumeMealMotion();
                if (saved != SwimRequest.None) machine.StartMotion(saved, Time.time, events);
            }
            machine.Step(gears, gestureList, Time.time, PointerPoint, pointerIdle, Body(), events, jumpDown, flipDown);
            if (pickup && pickup.isActiveAndEnabled)
            {
                bool interrupt = jumpDown || flipDown || gestureList.Exists(g =>
                    g.kind is GestureKind.GoPress or GestureKind.BackPress or GestureKind.DivePress);
                pickup.ReadPointer(interacting, click, screen, interrupt);
            }
            else if (ball != null && !pickup)
            {
                if (rider != null && (rider.JumpActive || rider.Maneuvering)) ball.CancelReach();
                else if (grabDown && limbs != null && limbs.isActiveAndEnabled
                    && ball.BeginReach(GripCentre, chest.right, transform.right, machine.Gear == Gear.Park, 0.48f * BodyLength))
                    machine.Select(Time.time, events);
                if (click && CanThrowBall && (ribbon == null || swimPointerValid))
                {
                    Vector3 grip = GripCentre, aim = Flat(PointerPoint - grip);
                    if (!swimPointerValid || aim.sqrMagnitude < Mathf.Pow(0.08f * BodyLength, 2f)) aim = Flat(transform.forward);
                    ball.TryThrow(grip, aim, body.GetPointVelocity(grip), water.SurfaceY, 5.2f * BodyLength);
                }
            }
            foreach (var g in gestureList) Gestured?.Invoke(g);
            foreach (var e in events) Emit(e);
        }

        private void Emit(ControlEvent e)
        {
            if (logEvents) Debug.Log($"[OtterControls] {e} at {e.time:F2}s", this);
            Control?.Invoke(e);
        }

        private void FixedUpdate()
        {
            if (body == null) return;
            float dt = Time.fixedDeltaTime;
            if (SwimCurveActive) strokeDistance += StrokeReached(body.position);
            StepDive(dt);
            ReadContacts();
            if (!water || water.Current == null || (rider && rider.JumpActive)) flow = default;
            else flow.Sample(water, body, Mathf.Max(.1f, BodyLength), dt);
            previousCurrent = WaterVelocity;
            if (pickup && pickup.isActiveAndEnabled) pickup.Float(dt);
            else if (ball != null && water != null) ball.Step(dt, water.SurfaceY);
            pawLoad = Mathf.Lerp(pawLoad, HoldingBall ? 1f : 0f, 1f - Mathf.Exp(-9f * dt));
            if (rider != null && rider.JumpActive)
            {
                SwimCurveActive = false;
                ribbonHandoff = default;
                SwimCurveDip = SwimCurveDipRate = SwimCurveBankDeg = SwimCurveYawRate = SwimCurveBaseYawRate = 0f;
                return;
            }
            bool dolphin = CanSteerDolphinSwim;
            bool onBack = CanSteerBackstroke;
            if (pickup && pickup.isActiveAndEnabled && pickup.Swim(dt, out Vector3 chord))
            {
                if (pickup.Treading)
                {
                    SwimCurveActive = false;
                    groundChord = chord;
                    float turn = Vector3.SignedAngle(body.rotation * Vector3.forward, pickup.Heading, Vector3.up);
                    float rateDeg = Mathf.Clamp(turn * 10f, -130f, 130f);
                    ApplySwimStep(dt, Vector3.up * (rateDeg * Mathf.Deg2Rad), ContactCorrection(chord / dt));
                }
                else SteerPickup(dt, chord);
                return;
            }
            if (pickupNeedsHandoff)
            {
                // An interrupted reach can still be banked. Let the normal
                // entry carry reconcile it with the new command.
                pickupNeedsHandoff = false;
                SwimCurveActive = false;
            }
            if (dolphin || CanSteerProneSwim || onBack)
            {
                SteerRibbon(dt, dolphin, onBack);
                return;
            }
            SwimCurveActive = false;
            ribbonHandoff.Step(false, dt);
            float oldDip = SwimCurveDip;
            SwimCurveDip = Mathf.MoveTowards(oldDip, 0f, BodyLength * dt);
            SwimCurveDipRate = (SwimCurveDip - oldDip) / dt;
            SwimCurveBankDeg = Mathf.MoveTowards(SwimCurveBankDeg, 0f, 180f * dt);
            SwimCurveYawRate = SwimCurveBaseYawRate = 0f;
            // toward the heading at the brain's yaw rate target, swinging round mostly while the turning strokes push
            float rate = brain != null && brain.isActiveAndEnabled ? brain.Demand.yawRateTarget * Mathf.Deg2Rad : 0f;
            if (strokes != null && strokes.isActiveAndEnabled) rate *= strokes.Turn;
            if (!(rider && rider.Maneuvering))
                rate += flow.TurnRate * (machine.Gear == Gear.Park ? .35f : 1f);
            Vector3 w = body.angularVelocity;
            w.y = Mathf.Lerp(w.y, rate, 1f - Mathf.Exp(-dt / Mathf.Max(1e-3f, turnResponse)));
            body.angularVelocity = w;

            if (machine.Braking)
            {
                Vector3 v = body.velocity - WaterVelocity;
                v.y = 0f;
                float speed = v.magnitude;
                if (speed > 1e-4f) body.AddForce(-v / speed * Mathf.Min(speed, brakeBL * BodyLength * dt), ForceMode.VelocityChange);
            }
        }

        // Only the space occupied by the swimmer, plus a short easing band. A wall
        // removes the component into it, never choosing a direction along its face.
        private void ReadContacts()
        {
            contactCount = 0;
            Blocked = false;
            if (contactLayers.value == 0 || !machine.Selected || (rider && rider.JumpActive)) return;
            float stop = .52f * RibbonLength, edge = stop + ContactBand;
            var scene = gameObject.scene.GetPhysicsScene();
            int count;
            while ((count = scene.OverlapSphere(body.position, edge, contacts, contactLayers,
                QueryTriggerInteraction.Ignore)) == contacts.Length)
            {
                Array.Resize(ref contacts, contacts.Length * 2);
                Array.Resize(ref walls, contacts.Length);
            }
            for (int i = 0; i < count; i++)
            {
                var c = contacts[i];
                if (c.attachedRigidbody == body || c.transform.IsChildOf(transform)
                    || Physics.GetIgnoreLayerCollision(gameObject.layer, c.gameObject.layer)
                    || c is not (BoxCollider or CapsuleCollider or SphereCollider or MeshCollider { convex: true })) continue;
                Vector3 away = body.position - c.ClosestPoint(body.position);
                float gap = away.magnitude;
                if (gap >= edge || Flat(away).sqrMagnitude < .25f * gap * gap || gap < 1e-5f) continue;
                float radius = pickup ? pickup.ContactRadius(c, stop) : stop;
                walls[contactCount++] = (Flat(away).normalized, gap - radius);
            }
            if (pickup && pickup.NearestLedge != null && pickup.NearestLedge(body.position, out var outward, out float clearance))
                walls[contactCount++] = (outward, clearance);
        }

        private float diveBrace;
        private float WallSupport(Vector3 heading, float dt)
        {
            float support = 0f, proximity = 0f;
            for (int i = 0; i < contactCount; i++)
            {
                var (normal, clearance) = walls[i];
                float near = Mathf.InverseLerp(ContactBand, 0f, clearance);
                float into = Mathf.Max(0f, -Vector3.Dot(heading, normal));
                support = Mathf.Max(support, into * near);
                proximity = Mathf.Max(proximity, near);
            }

            // A diver can still pivot as the nose goes parallel. Ease out over
            // at most one body length (one second at rest) as the tail clears.
            // This affects steering only. Collision uses the current gaps.
            if (!divePath.Under || swimAim == Vector3.zero) diveBrace = 0f;
            else if (proximity > 0f || diveBrace > 0f)
            {
                float travel = Flat(body.position - swimStepOrigin).magnitude / Mathf.Max(.1f, RibbonLength);
                diveBrace = Mathf.Max(proximity, diveBrace - Mathf.Max(dt, travel));
                float pivot = Mathf.SmoothStep(0f, 1f, diveBrace * 2f);
                support = Mathf.Max(support, pivot * divePath.Weight);
            }
            return support;
        }

        private const float ClosingRate = 10f;

        // Web thrust runs after the ribbon. A late kick may spend whatever
        // closing speed is left, but cannot push the nose back into the rock.
        // Keep tangential thrust and the vertical impulse unchanged.
        internal Vector3 LimitDiveKick(Vector3 impulse)
        {
            if (contactCount == 0 || !divePath.Under) return impulse;
            Vector3 velocity = body.GetPointVelocity(body.position);
            float mass = body.mass;
            for (int i = 0; i < contactCount; i++)
            {
                var (normal, clearance) = walls[i];
                float room = ClosingRate * Mathf.Max(0f, clearance) + Vector3.Dot(velocity, normal);
                float excess = -Vector3.Dot(impulse, normal) - mass * Mathf.Max(0f, room);
                if (excess > 0f) impulse += normal * excess;
            }
            return impulse;
        }

        internal Vector3 ContactCorrection(Vector3 velocity)
        {
            Vector3 correction = Vector3.zero;
            for (int i = 0; i < contactCount; i++)
            {
                var (normal, clearance) = walls[i];
                // Limit closing speed by the remaining gap. Late kicks can push the
                // muzzle past the stop, so gently recover only that shortfall.
                float minimum = Mathf.Min(-ClosingRate * clearance, .4f * BodyLength);
                float speed = Vector3.Dot(velocity + correction, normal);
                if (speed <= 0f && speed < minimum) correction += normal * (minimum - speed);
            }
            return correction;
        }

        // Pickup supplies a different horizontal chord to the same surface ribbon.
        // Keep the entry, heave, kick budget and preview alive through both arcs.
        private void SteerPickup(float dt, Vector3 chord)
        {
            bool onBack = machine.Posture == Posture.Supine;
            if (!SwimCurveActive || backstroke != onBack)
            {
                backstroke = onBack;
                ribbonHandoff.Begin();
                RibbonEntryId++;
            }
            SwimCurveActive = true;
            pickupNeedsHandoff = !pickup.Recovered;
            beforeDrive = ribbonHandoff.Drive;
            beforeEntry = ribbonHandoff.Entry;
            ribbonHandoff.Step(false, dt);
            beforeDip = SwimCurveDip;
            SwimCurveDip = Mathf.MoveTowards(beforeDip, pickup.Dip, 1.7f * BodyLength * dt);
            SwimCurveDipRate = (SwimCurveDip - beforeDip) / dt;
            swimStepOrigin = body.position;
            groundChord = chord;
            swimStepChord = chord - WaterVelocity * dt;
            swimStepAim = pickup.Heading;
            swimPaddle = pickup.Paddle;
            swimError = swimStepBL = swimStepRoomBL = 0f;
            swimPaddling = false;
            diveBrace = projectedLoss = 0f;
            swimDrivePace = pickup.Speed;
            swimStepSteering = default;
            // The next free stroke leaves along the recovery tangent. Preview
            // from this heading too, without replaying a pre-pickup Coil.
            beforeSwimStep.Seed(pickup.Heading, 0f, SwimCurveBankDeg);
            SwimCurveBankDeg = Mathf.MoveTowards(SwimCurveBankDeg, 0f, 180f * dt);
            swimCurve.Seed(pickup.Heading, 0f, SwimCurveBankDeg);
            float yaw = Vector3.SignedAngle(body.rotation * Vector3.forward, pickup.Heading, Vector3.up);
            SwimCurveBaseYawRate = Mathf.Clamp(yaw / dt, -270f, 270f);
            ApplySwimStep(dt, Vector3.up * (SwimCurveBaseYawRate * Mathf.Deg2Rad), Vector3.zero);
        }

        private void SteerRibbon(float dt, bool dolphin, bool onBack)
        {
            float length = Mathf.Max(0.1f, RibbonLength);
            Vector3 current = WaterVelocity;
            Vector3 horizontal = Flat(body.GetPointVelocity(body.position) - current);
            Vector3 facing = Flat(body.rotation * Vector3.forward).normalized;
            float speed = horizontal.magnitude;
            float wantedPace = machine.SpeedBL * BodyLength;
            // Only project the requested pace. The rigidbody's measured
            // velocity is already horizontal and must not lose cos(pitch) each tick.
            if (water && water.Profile != null)
            {
                float grade = Vector3.Dot(water.Grade(body.position), facing);
                wantedPace /= Mathf.Sqrt(1f + grade * grade);
            }
            if (!SwimCurveActive || onBack != backstroke || (body.position - swimStepOrigin).sqrMagnitude > 0.25f)
            {
                backstroke = onBack;
                // Preserve the arriving velocity, but never seed a forward
                // trajectory from a drifting hull's sideways or reverse slip.
                float along = Mathf.Max(0f, Vector3.Dot(horizontal, facing));
                entrySlip = horizontal - facing * along;
                speed = along;
                diveBrace = projectedLoss = 0f;
                entryDip = SwimCurveDip;
                entryDipRate = SwimCurveDipRate;
                entryYaw = body.angularVelocity.y;
                ribbonHandoff.Begin();
                RibbonEntryId++;
                swimCurve.Seed(facing, body.angularVelocity.y * length / Mathf.Max(speed, 0.2f * length), SwimCurveBankDeg);
                swimDrivePace = speed;
                swimPaddling = false;
                SwimCurveActive = true;
            }
            else
            {
                // Contacts are still solved by the rigidbody. Only keep the section of the route
                // that was actually travelled; a blocked step cannot scroll the Coil past the body.
                float reached = StrokeFraction;
                if (reached < 0.999f)
                {
                    swimCurve = beforeSwimStep;
                    swimCurve.Step(swimStepAim, swimStepBL * reached, swimStepRoomBL, swimStepSteering);
                }
            }

            // One travel budget for steering and pitch. Transfer longitudinal
            // drag and kick impulse with it, independently of the fluke pose.
            beforeDrive = ribbonHandoff.Drive;
            beforeEntry = ribbonHandoff.Entry;
            ribbonHandoff.Step(dolphin, dt, divePath.ChangingDepth);
            Vector3 slip = entrySlip * (1f - ribbonHandoff.Entry);
            speed = Mathf.Max(0f, Vector3.Dot(horizontal - slip, swimCurve.Heading));
            float drive = ribbonHandoff.Drive;
            float paceDrive = ribbonHandoff.PaceDrive;
            swimDrivePace = paceDrive > 0f ? Mathf.MoveTowards(swimDrivePace, wantedPace, 2f * BodyLength * dt) : speed;
            // Reusing the already projected speed would multiply it by cos(angle)
            // on every tick of a glide. Restore only the last projection, bounded
            // by real motion so a swimmer pushing head-on can't store a launch.
            float swimPace = Mathf.Lerp(speed + Mathf.Min(projectedLoss, speed), swimDrivePace, paceDrive);
            // Allow a blocked swimmer to pivot without spending forward travel.
            float support = WallSupport(swimCurve.Heading, dt);
            if (support > 0f) swimCurve.TurnAtContact(swimAim, support, dt);
            swimStepOrigin = body.position;
            beforeSwimStep = swimCurve;
            // Preserve the selected gear but coast when Q borrows the pointer.
            // The command resumes through the regular pace controller.
            if (pickup && pickup.Preview)
            {
                float coast = Mathf.Min(wantedPace, .37f * length);
                swimPace = Mathf.Min(swimPace, Mathf.MoveTowards(speed, coast, 2.8f * length * dt));
                swimDrivePace = swimPace;
            }
            swimStepBL = Mathf.Min(swimPace * dt / length, 0.25f);
            // A backstroke turn stays afloat. Never inject a belly-down coil below the surface.
            swimStepRoomBL = onBack || support > .01f ? 0f : (body.position.y - water.BedAt(body.position) - dive.floorClearance - SwimCurveDip) / length;
            Vector3 aim = machine.Selected ? swimAim : Vector3.zero;
            // Lean into cross-flow a little while the player actively steers. Feed the
            // existing curvature planner, so this can never bypass its joint limits.
            if (aim != Vector3.zero && current != Vector3.zero)
            {
                Vector3 across = Vector3.ProjectOnPlane(current, aim);
                float pace = Mathf.Max(.3f * length, wantedPace);
                aim = (aim - (1f - support) * Vector3.ClampMagnitude(.38f * across / pace, .22f)).normalized;
            }
            swimStepAim = flow.Bend(aim != Vector3.zero ? aim : swimCurve.Heading, support, swimPace / length);
            swimError = swimCurve.SteeringError(swimStepAim);
            float from = Mathf.Lerp(40f, Mathf.Clamp(dolphinPaddleFrom, 10f, 120f), drive);
            float reach = Mathf.Abs(swimError);
            swimPaddling = !onBack && !PawsBusy && reach >= (swimPaddling ? from - 10f : from);
            swimPaddle = swimPaddling ? -Mathf.Sign(swimError) * (1f - pawLoad)
                * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from - 10f, from + 27f, reach)) : 0f;
            float assist = swimPaddle != 0f && limbs != null
                ? limbs.EffectiveForeStroke(swimError > 0f ? LimbId.FL : LimbId.FR) : 0f;
            swimStepSteering = onBack
                ? new ForepawTurn(swimPace / length, 0f, pawLoad, 0f, SwimBend, length, backstroke: true)
                : new ForepawTurn(swimPace / length, assist, pawLoad, forepawTurnGain, SwimBend, length);
            swimStepChord = length * Flat(swimCurve.Step(swimStepAim, swimStepBL, swimStepRoomBL, swimStepSteering));
            if (drive < 1f && swimStepChord.sqrMagnitude > 1e-12f)
            {
                // Match the physical travel budget to the arc including the changing Coil offset.
                float distance = swimStepBL * length;
                float chord = swimStepChord.magnitude;
                swimStepBL *= Mathf.Lerp(Mathf.Clamp(distance / chord, 0.65f, 1.35f), 1f, drive);
                swimCurve = beforeSwimStep;
                swimStepChord = Mathf.Lerp(distance, chord, drive)
                    * Flat(swimCurve.Step(swimStepAim, swimStepBL, swimStepRoomBL, swimStepSteering)).normalized;
            }
            beforeDip = SwimCurveDip;
            SwimCurveDip = swimCurve.OffsetBL.y * length
                + SwimTrajectoryHandoff.Carry(entryDip, entryDipRate, ribbonHandoff.EntryProgress);
            SwimCurveDipRate = (SwimCurveDip - beforeDip) / dt;
            SwimCurveBankDeg = swimCurve.BankDeg;
            SwimCurveBaseYawRate = swimCurve.CurvatureBL * swimPace / length * Mathf.Rad2Deg;
            Vector3 w = body.angularVelocity;
            const float maxCorrection = 720f;
            Vector3 tangent = swimStepChord.sqrMagnitude > 1e-12f ? swimStepChord : support > 0f ? swimCurve.Heading : facing;
            float yaw = Mathf.Clamp(Vector3.SignedAngle(facing, tangent, Vector3.up) / dt, -maxCorrection, maxCorrection) * Mathf.Deg2Rad;
            // The roll may leave the root still facing away from its travel.
            // Keep that incoming chord and start steering it immediately, but
            // let the root catch up without spending the entire angle in one tick.
            w.y = Mathf.Lerp(entryYaw, yaw, ribbonHandoff.Entry);
            // Swim, pitch and turn in the water frame. Only the world chord gets drift.
            groundChord = swimStepChord + (current + slip) * dt;
            Vector3 correction = ContactCorrection(groundChord / dt);
            projectedLoss = 0f;
            if (correction != Vector3.zero)
            {
                // Match next tick's forward speed measurement. Comparing it
                // with the slide magnitude would apply the cosine twice.
                Vector3 slide = swimStepChord / dt + correction;
                float retained = Mathf.Max(0f, Vector3.Dot(slide, swimCurve.Heading));
                projectedLoss = Mathf.Max(0f, Mathf.Min(swimPace, wantedPace) - retained);
            }
            Blocked = correction.sqrMagnitude > 1e-8f || support > .01f;
            ApplySwimStep(dt, w, correction);
        }

        private void ApplySwimStep(float dt, Vector3 w, Vector3 correction)
        {
            // Rigidbody.velocity is for the centre of mass. Both planners follow
            // the rig root and leave vertical velocity to the same heave guide.
            Vector3 com = body.worldCenterOfMass - body.position;
            Vector3 orbit = Quaternion.AngleAxis(w.y * dt * Mathf.Rad2Deg, Vector3.up) * com - com;
            body.velocity = (groundChord + Flat(orbit)) / dt + correction + Vector3.up * body.velocity.y;
            SwimCurveYawRate = w.y * Mathf.Rad2Deg;
            body.angularVelocity = w;
        }

        private float StrokeFraction => swimStepChord.sqrMagnitude > 1e-12f
            ? StrokeReached(body.position) / swimStepChord.magnitude : 1f;
        private float DisplayPhase => body.interpolation == RigidbodyInterpolation.Interpolate ? SwimRenderProgress : 1f;
        private float ShownFraction => StrokeFraction * DisplayPhase;

        // Extrapolate the route from the displayed point, not from the next physics pose.
        // A preview never consumes Coil travel or changes the command sent to the rigidbody.
        internal bool TryPreviewRibbon(out DolphinSwimCurve shown, out Vector3 aim, out float roomBL, out ForepawTurn steering)
        {
            shown = beforeSwimStep;
            aim = swimStepAim;
            roomBL = swimStepRoomBL;
            steering = swimStepSteering;
            // Input can switch gait between physics steps. The last travelled curve is
            // still a valid preview until the next step picks up the new gait.
            if (!RibbonSteering) return false;
            shown.Step(aim, swimStepBL * ShownFraction, roomBL, steering);
            return true;
        }

        private RigCurvature SwimBend => !divePath.DivingOrSurfacing && machine.Gear != Gear.Park
            && brain != null && !brain.Posture.IsFlipping ? rider.AppliedBend : default;

        // Move both palm targets and the ball down the sternum together.
        // Keep the last displayed grip for throws that begin in Update.
        internal Transform ChestBone => chest;
        internal Vector3 MouthPoint => head
            ? head.position + BodyLength * (.285f * head.up + .039f * head.forward) : chest.position;
        internal Vector3 BiteDirection => head ? .52f * head.up + .854f * head.forward : chest.forward;
        internal Vector3 PawGrip => pickup && pickup.Action is PocketMove.Eat or PocketMove.Stow or PocketMove.Take or PocketMove.Swap
            ? pickup.MoveGrip(RestGrip, true) : FloatBallPosition;
        private Vector3 GripCentre
        {
            get
            {
                Vector3 normal = HoldingBall ? RestGrip - chest.up * gripSlide : RestGrip;
                return pickup && HoldingBall ? pickup.MoveGrip(normal) : normal;
            }
        }

        internal void BeginDock(OtterFloatBall target)
        {
            ball = target;
            machine.Dock(machine.Upright, Time.time, events);
        }
        internal void RaiseForDock() => machine.Dock(true, Time.time, events);
        internal void SelectPickup(OtterFloatBall target)
        {
            ball = target;
            machine.BeginPickup(Time.time, events);
        }

        internal bool PawsCanReach(Vector3 point, float radius) =>
            limbs && limbs.isActiveAndEnabled && limbs.CanReachFromStand(point, radius);
        internal bool ReachPickup(float duration) =>
            ball.BeginReach(GripCentre, chest.right, transform.right, false, .50f * BodyLength, duration);
        internal void ReleasePickup() => ball = null;
        internal void PrepareThrow() => machine.PrepareThrow(Time.time, events);

        private Vector3 RestGrip
        {
            get
            {
                if (chest == null) return transform.position;
                float length = BodyLength;
                // Move off the sternum as it rolls out from under the ball.
                float roll = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, .18f, chest.forward.y));
                // Support the raised chest, allowing the ball to sink slightly into soft tissue.
                float lift = HoldingBall ? .019f * GripLift * Cradle : 0f;
                Vector3 ready = pickup && HoldingBall ? pickup.GripOffset(chest) : Vector3.zero;
                return chest.position + length * (.032f * chest.up + (.276f + .0075f * roll + lift) * chest.forward + ready);
            }
        }

        private float FitGrip(Vector3[] surface)
        {
            if (surface == null) return 0f;
            Quaternion local = Quaternion.Inverse(head.rotation);
            Vector3 centre = local * (ball.CarriedPosition(RestGrip, chest.rotation) - head.position);
            Vector3 up = local * chest.up;
            float radius = BallRadius + .012f * BodyLength + (pickup ? pickup.MuzzleClearance : 0f);
            float slide = 0f;
            // Intersect each sample's clearance sphere with the grip's line of travel.
            // Only the head-facing side can block a slide towards the belly.
            foreach (Vector3 p in surface)
            {
                Vector3 d = p - centre;
                float along = Vector3.Dot(d, up);
                if (along < 0f || along + slide >= radius) continue;
                float chord2 = radius * radius - (d.sqrMagnitude - along * along);
                if (chord2 > 0f) slide = Mathf.Max(slide, Mathf.Sqrt(chord2) - along);
            }
            // Keep the catch continuous and let the paws settle back after a turn.
            return Mathf.Max(slide * Cradle, gripSlide * Mathf.Exp(-14f * Time.deltaTime));
        }

        internal float BallReach(LimbId paw) => Eating ? pickup.MealReach
            : pickup && pickup.Action == PocketMove.Swap ? pickup.SwapReach : ball.ReachWeight(paw);
        internal float GripLift => neck ? neck.ThroatCompression : 0f;
        internal float Cradle => ball.Cradle;
        internal float SupportSide => ball.SupportSide;
        internal bool Eating => pickup && pickup.Action == PocketMove.Eat;
        internal float OfferLift => Eating ? pickup.Meal.lift :
            pickup && pickup.Action == PocketMove.Swap ? pickup.SwapSupport : 0f;
        internal float BallRadius => ball.Radius * (Eating ? pickup.Meal.size : 1f);
        internal float GripRadius => ball.Radius * (Eating ? pickup.Meal.GripSize : 1f);

        internal void CheckBallContact(Vector3 left, Vector3 right)
        {
            if (ball?.Reaching == true) ball.CheckContact(left, right, GripCentre, chest.rotation);
        }

        private Vector3 SurfacePointerAim()
        {
            Vector3 aim = Flat(PointerPoint - SurfaceAimOrigin);
            float deadZone = 0.08f * RibbonLength;
            return swimPointerValid && aim.sqrMagnitude > deadZone * deadZone ? aim.normalized : Vector3.zero;
        }

        private GearBody Body()
        {
            Vector3 v = body.velocity - WaterVelocity;
            v.y = 0f;
            bool ribbon = InputOverride is IRibbonInput || InputOverride == null && RibbonPointerCamera != null;
            return new GearBody
            {
                position = body.position, head = ribbon || CanSteerDolphinSwim || CanSteerProneSwim || CanSteerBackstroke ? SurfaceAimOrigin : HeadPoint,
                forward = transform.forward, speedBL = v.magnitude / BodyLength,
                underwater = divePath.Under, divingOrSurfacing = divePath.DivingOrSurfacing,
                changingDepth = divePath.ChangingDepth,
                airborne = rider != null && rider.JumpAirborne,
                jumping = rider != null && rider.JumpActive,
                maneuvering = rider != null && rider.isActiveAndEnabled && rider.Maneuvering,
                postureManeuver = rider != null && rider.isActiveAndEnabled && rider.OnPostureManeuver,
                standingPosePending = periscope != null && periscope.isActiveAndEnabled && (periscope.Weight < 1f
                    || brain != null && brain.isActiveAndEnabled && (brain.Posture.Current != Posture.Prone || brain.Posture.IsFlipping)),
            };
        }

        // The next render can request a dive before it sees a single ordinary physics tick.
        // Its travel budget starts at the actual handoff, not at the last airborne render.
        internal void ObserveJumpRelease() => lastPosition = body.position;

        // the way through the depth on by how far the body swam ahead this frame: not by a drift back, which would run
        // the way on ahead of the body, nor by a jump of the body (placed anew)
        private void StepDive(float dt)
        {
            Vector3 step = Flat(body.position - lastPosition) - previousCurrent * dt;
            lastPosition = body.position;
            if (rider != null && rider.JumpActive) return;
            float floor = water != null ? water.SurfaceY - water.FloorY : float.PositiveInfinity;
            float supine = brain != null ? brain.Posture.SupineFraction : 0f;
            bool held = rider != null && rider.isActiveAndEnabled && rider.Maneuvering;
            // The roll already spent its last physics step reaching DivePath.Join.
            // The first free tick measures that same step, not fresh dive travel.
            float moved = held || depthOwnedByManeuver ? 0f : DiveTravelDistance(step, transform.forward, machine.Diving || divePath.Under);
            // A bank clips the horizontal chord, but the swimmer can still
            // descend or surface. Let only the depth guide use the missing
            // part of a cruise stroke while supported by a contact.
            if (Blocked && !held && !depthOwnedByManeuver && (machine.Diving || divePath.ChangingDepth))
                moved = Mathf.Max(moved, Mathf.Min(gears.cruiseSpeedBL, gears.diveSpeedBL) * BodyLength * dt);
            depthOwnedByManeuver = held;
            // With horizontal pace v the guide needs v² / bend of vertical acceleration.
            // Leave room for the dolphin wave, changes of pace and tracking error.
            const float diveShare = 0.60f;
            float maxPaceBL = Mathf.Max(gears.sprintSpeedBL, gears.diveSpeedBL);
            float bend = BodyLength * maxPaceBL * maxPaceBL / (diveShare * PathRider.HeaveAccelBL);
            var rig = rider != null && rider.isActiveAndEnabled ? rider.AppliedBend : default;
            if (divePath.Step(dive, machine.Diving, machine.Descending, moved, supine, floor, dt, held, bend, rig))
                Emit(new ControlEvent { kind = ControlEventKind.Kick, time = Time.fixedTime, strength = dive.plungeKick });
        }

        /// <summary>Distance that advances the way through the depth. While diving, every part of the actual horizontal
        /// arc counts, so steering can reshape the way but cannot stop its descent; afloat, only forward travel counts.</summary>
        public static float DiveTravelDistance(Vector3 step, Vector3 forward, bool divePriority)
        {
            step = Flat(step);
            if (step.magnitude > 0.5f) return 0f;
            if (divePriority) return step.magnitude;
            forward = Flat(forward);
            return forward.sqrMagnitude > 1e-8f ? Mathf.Max(0f, Vector3.Dot(step, forward.normalized)) : 0f;
        }

        private bool TryPointerPoint(Vector2 screen, out Vector3 point)
        {
            point = default;
            var cam = PointerCamera;
            if (cam == null) return false;
            var ray = cam.ScreenPointToRay(screen);
            if (!new Plane(Vector3.up, new Vector3(0f, PointerY, 0f)).Raycast(ray, out float distance)) return false;
            point = ray.GetPoint(distance);
            return true;
        }

        private bool OverOtter(Vector3 point) => Flat(point - GrabPoint).magnitude <= RingRadius * (PointerOverOtter ? 1f + ringMargin : 1f);

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
