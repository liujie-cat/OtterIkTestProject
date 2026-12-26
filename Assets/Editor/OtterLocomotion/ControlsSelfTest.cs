using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>
    /// Plays scripted keys and pointer through ControlGestures and GearMachine against a body held still facing +z,
    /// its head at Head, and checks each rule of the controls (行动操作). Writes Logs/Controls_SelfTest.txt; needs no
    /// scene and no Play.
    /// </summary>
    static class ControlsSelfTest
    {
        const float Frame = 1f / 60f;
        static readonly Vector3 Head = new Vector3(0f, 0f, 0.2f);

        class Sim
        {
            public readonly GestureSettings gs = new GestureSettings();
            public readonly GearSettings settings = new GearSettings();
            public readonly GearMachine gears = new GearMachine();
            public readonly List<ControlEvent> events = new List<ControlEvent>();
            readonly ControlGestures input = new ControlGestures();
            readonly List<Gesture> gestures = new List<Gesture>();
            public float time, speedBL;
            public bool airborne, underwater, divingOrSurfacing, changingDepth, maneuvering, postureManeuver, jumping, standingPosePending;
            /// <summary>The keyboard reports each key going down, as OtterControls reads it; off, only the polled state comes through.</summary>
            public bool keyEvents = true;
            bool wasGo, wasBack, wasDive, wasJump;
            public Vector3 point = new Vector3(0f, 0f, 1f), head = Head, forward = Vector3.forward;
            /// <summary>Times it rolled between back and belly, and whether it stood up, since it started.</summary>
            public int Rolls;
            public bool StoodUp;
            Posture lay;

            public Sim(Gear start = Gear.Park)
            {
                gears.Reset(Body, start);
                lay = gears.Posture;
            }

            GearBody Body => new GearBody
            {
                position = Vector3.zero, head = head, forward = forward, speedBL = speedBL, airborne = airborne,
                underwater = underwater, divingOrSurfacing = divingOrSurfacing, changingDepth = changingDepth,
                maneuvering = maneuvering, jumping = jumping,
                postureManeuver = postureManeuver, standingPosePending = standingPosePending,
            };

            public Sim Run(float seconds, bool go = false, bool back = false, bool onOtter = false, bool dive = false, bool jump = false)
            {
                for (float t = 0f; t < seconds - 1e-5f; t += Frame)
                {
                    gestures.Clear();
                    Vector3 at = onOtter ? Vector3.zero : point;
                    input.Step(gs, time, go, back, dive, gestures, keyEvents && go && !wasGo, keyEvents && back && !wasBack, keyEvents && dive && !wasDive);
                    wasGo = go;
                    wasBack = back;
                    wasDive = dive;
                    bool jumpDown = jump && !wasJump;
                    wasJump = jump;
                    gears.Step(settings, gestures, time, at, onOtter, Body, events, jumpDown);
                    if (gears.Posture != lay) Rolls++;
                    lay = gears.Posture;
                    StoodUp |= gears.Upright;
                    time += Frame;
                }
                return this;
            }

            public Sim Wait(float seconds) => Run(seconds);
            public Sim GestureAt(float timestamp, GestureKind kind)
            {
                time = timestamp;
                gestures.Clear();
                gestures.Add(new Gesture { kind = kind, time = time });
                gears.Step(settings, gestures, time, point, true, Body, events);
                return this;
            }

            public Sim GesturesAt(float timestamp, params GestureKind[] kinds)
            {
                time = timestamp;
                gestures.Clear();
                foreach (GestureKind kind in kinds) gestures.Add(new Gesture { kind = kind, time = time });
                gears.Step(settings, gestures, time, point, true, Body, events);
                return this;
            }

            public Sim LetGo() => Run(gs.releaseTime + Frame);
            public Sim Go() => Run(0.1f, go: true).LetGo();
            public Sim HoldGo(float seconds) => Run(seconds, go: true).LetGo();
            public Sim Back() => Run(0.1f, back: true).LetGo().Wait(.12f);
            public Sim Lookout() => Run(.08f, back: true).Wait(.10f).Run(.08f, back: true).LetGo();
            public Sim Dive() => Run(0.1f, dive: true).LetGo();
            public Sim HoldDive(float seconds) => Run(seconds, dive: true);
            public Sim Jump(bool holdGo = true) => Run(Frame, go: holdGo, jump: true).Run(Frame, go: holdGo);
            public Sim Flip()
            {
                gestures.Clear();
                gears.Step(settings, gestures, time, point, true, Body, events, flipPressed: true);
                return Run(Frame);
            }

            // the body's way through the depth, as DivePath would report it
            public Sim Under(bool under = true, bool moving = false)
            {
                underwater = under;
                divingOrSurfacing = moving;
                return Run(Frame);
            }

            public Sim Guide(float seconds, Vector3 to)
            {
                point = to;
                return Run(seconds);
            }

            public int Kicks => events.Count(e => e.kind == ControlEventKind.Kick);
            public int Jumps => events.Count(e => e.kind == ControlEventKind.Jump);
            public int Dives => events.Count(e => e.kind == ControlEventKind.Dive);
            public int Surfacings => events.Count(e => e.kind == ControlEventKind.Surface);
            public bool Supine => gears.Posture == Posture.Supine;
            public override string ToString() =>
                $"{(gears.Selected ? "selected" : "not selected")}, gear {gears.Gear}{(gears.Dolphin ? " wave" : "")}{(gears.Upright ? " upright" : "")}, {gears.Posture}, {gears.Gait}, {gears.SpeedBL:F2} BL/s" +
                $"{(gears.Diving ? ", diving" : "")}{(gears.Descending ? " deeper" : "")}{(underwater ? ", under" : "")}; events [{string.Join(", ", events)}]";
        }

        // sprinting in the wave, the go key still held
        static Sim InWave()
        {
            var s = new Sim(Gear.Cruise) { speedBL = 1.9f };
            return s.Run(0.4f, go: true);
        }

        [MenuItem("Tools/Otter Locomotion/Self-Test Controls")]
        public static void Run()
        {
            var lines = new List<string>();
            int failed = 0;
            void Check(string name, bool ok, Sim s)
            {
                lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {s}");
                if (!ok) failed++;
            }
            void CheckDemand(string name, bool ok, string result)
            {
                lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {result}");
                if (!ok) failed++;
            }

            var s = new Sim().Go();
            bool waiting = s.gears.Selected && !s.gears.Upright && s.Supine;
            s.Wait(5f);
            Check("第一次 W 同时选中并进入仰泳", waiting && s.gears.Gear == Gear.Slow && !s.StoodUp && s.Supine && s.Rolls == 0
                && s.events.Count == 2 && s.events[0].kind == ControlEventKind.Select && s.events[1].kind == ControlEventKind.Shift, s);
            s.Go();
            Check("第二次 W 进入俯泳，未重复选中", s.gears.Gear == Gear.Cruise && s.events.Count(e => e.kind == ControlEventKind.Select) == 1, s);

            s = new Sim { point = Head + Vector3.left, standingPosePending = true }.Lookout();
            bool roseInPlace = s.gears.Upright && !s.gears.Guided && s.gears.AimBlend == 0f && s.gears.SpeedBL == 0f
                && Vector3.Angle(s.gears.Heading, Vector3.forward) < 1f && Vector3.Angle(s.gears.BodyHeading, Vector3.forward) < 1f;
            s.standingPosePending = false;
            s.Guide(Frame, Head + Vector3.right);
            bool headLeads = s.gears.Guided && Vector3.Angle(s.gears.Heading, Vector3.right) < 1f
                && Vector3.Angle(s.gears.BodyHeading, Vector3.forward) < 1f;
            s.Wait(0.2f);
            Check("仰漂双击 S：原地站稳，再看向此刻的光标，身体随后转", roseInPlace && headLeads
                && Vector3.Angle(s.gears.BodyHeading, Vector3.right) < 1f, s);
            s.standingPosePending = true;
            s.Guide(Frame, Head + Vector3.left);
            Check("已站稳：姿势采样短暂变化不打断光标引导", s.gears.Guided && Vector3.Angle(s.gears.Heading, Vector3.left) < 1f, s);

            s = new Sim { point = Head + Vector3.left, standingPosePending = true }.Lookout().Back();
            Check("起身时 S 解除选中，不回放之前的转向", !s.gears.Selected && !s.gears.Guided && s.Supine
                && Vector3.Angle(s.gears.BodyHeading, Vector3.forward) < 1f && s.gears.SpeedBL == 0f, s);

            s = new Sim { point = Head + Vector3.right, standingPosePending = true }.Run(Frame, go: true);
            bool tookAimAtStart = s.gears.Guided && Vector3.Angle(s.gears.BodyHeading, Vector3.right) < 1f;
            s.Wait(0.5f);
            Check("按一下 W 开始慢游，全程仰着，不站，正常转向", s.gears.Gear == Gear.Slow && s.Supine
                && !s.StoodUp && s.Rolls == 0 && tookAimAtStart, s);

            s = new Sim().Run(.10f, go: true).Wait(.32f).Go();
            Check("间隔约 0.42 秒按两次 W 进入巡航",
                s.gears.Gear == Gear.Cruise && !s.StoodUp && s.Rolls == 1, s);

            s = new Sim().Go().Go().Go().Wait(0.5f);
            Check("快速三次点按不会额外翻身", s.gears.Gear == Gear.Cruise && s.gears.Posture == Posture.Prone && !s.StoodUp && s.Rolls == 1, s);

            s = new Sim().Run(0.08f, go: true).Run(0.04f).Run(0.08f, go: true).LetGo().Wait(0.5f);
            Check("两次 W 仅松开 40 毫秒也能进入巡航", s.gears.Gear == Gear.Cruise && !s.StoodUp && s.Rolls == 1, s);

            s = new Sim().Run(0.08f, go: true).Run(0.04f).Run(0.08f, go: true).Run(0.04f).Run(0.08f, go: true).LetGo().Wait(0.5f);
            Check("手快连按三下 W（中间只松开 40 毫秒）：只翻一次成俯身", s.gears.Gear == Gear.Cruise && s.gears.Posture == Posture.Prone && !s.StoodUp && s.Rolls == 1, s);

            s = new Sim().Go().Lookout().Guide(0.5f, Head + Vector3.right);
            Check("选中后双击 S：瞭望时光标引导转向", s.Kicks == 0 && s.gears.Upright && Vector3.Angle(s.gears.Heading, Vector3.right) < 1f, s);

            s = new Sim().Lookout().Wait(0.5f).Go();
            bool lying = !s.gears.Upright && s.Supine && s.gears.Gear == Gear.Slow;
            s.Back();
            waiting = !s.gears.Upright && s.Supine;
            s.Wait(0.5f);
            Check("站立按 W 直接仰泳；慢游按 S 回停驻，持续仰漂", lying && waiting && s.gears.Gear == Gear.Park && s.gears.Selected && !s.gears.Upright, s);

            foreach (var start in new[] { Gear.Park, Gear.Slow, Gear.Cruise, Gear.Sprint })
            {
                s = new Sim(start).Lookout().Wait(.5f);
                Check($"{start} 双击 S 直接瞭望，中途不降档翻身", s.gears.Selected && s.gears.Upright && s.gears.Gear == Gear.Park
                    && s.gears.Gait == Gait.Rest && s.Rolls == (start <= Gear.Slow ? 1 : 0)
                    && !s.events.Any(e => e.kind == ControlEventKind.Deselect || e.kind == ControlEventKind.Shift && e.to != Gear.Park), s);
            }
            s = new Sim(Gear.Cruise).Run(.06f, back: true).Wait(.04f).Run(.06f, back: true).LetGo();
            Check("S 松开不到去抖时间，有第二次键盘按下事件时仍识别双击", s.gears.Upright && s.Rolls == 0, s);
            s = InWave().Run(.08f, go: true, back: true).Run(.10f, go: true).Run(.08f, go: true, back: true).Run(.6f, go: true);
            Check("海豚泳保持 W 双击 S，直接瞭望，原按键不会再触发加速或跃水", s.gears.Upright && !s.gears.Dolphin && !s.gears.JumpEligible && !s.gears.Braking, s);
            s = new Sim(Gear.Cruise).Run(.08f, back: true).Wait(.1f).Run(.08f, dive: true, back: true).LetGo().Under().Lookout();
            Check("第二下 S 同时下潜，水下再双击也不瞭望", !s.StoodUp && s.gears.Underwater && s.gears.Gear == Gear.Cruise, s);
            s = new Sim(Gear.Cruise) { airborne = true }.Lookout();
            s.airborne = false;
            s.Wait(.5f);
            Check("空中双击 S 不在落水后补发", !s.StoodUp && s.gears.Gear == Gear.Cruise, s);

            s = new Sim().Lookout().Wait(0.5f).Dive();
            bool diving = s.gears.Diving && !s.gears.Upright && s.gears.Posture == Posture.Prone;
            s.Under().Dive().Under(false);
            int rolls = s.Rolls;
            waiting = !s.gears.Upright && s.gears.Posture == Posture.Prone;
            s.Wait(0.5f);
            Check("站立下潜再上浮：持续俯泳巡航，不自动站立", diving && waiting && !s.gears.Diving
                && s.gears.Gear == Gear.Cruise && !s.gears.Upright && s.Rolls == rolls, s);

            s = new Sim().Lookout().Wait(0.5f).Back();
            Check("站立点 S 解除选中：躺回仰姿", !s.gears.Selected && !s.gears.Upright && s.Supine, s);
            s = new Sim().Lookout().Wait(.5f).Lookout().Wait(.5f);
            Check("瞭望时再次双击 S 回到仰漂，只解除选中一次", !s.gears.Selected && !s.gears.Upright && s.Supine
                && s.events.Count(e => e.kind == ControlEventKind.Deselect) == 1, s);
            s = new Sim(Gear.Cruise).Run(.08f, back: true).Wait(.22f).Back();
            Check("两次 S 间隔超过双击窗口，依次从巡航降至慢游和仰漂", !s.StoodUp && s.gears.Gear == Gear.Park
                && s.gears.Selected && s.events.Count(e => e.kind == ControlEventKind.Shift) == 2, s);

            s = new Sim().Run(0.6f, go: true).LetGo();
            Check("第一次按住 W 保持仰泳，不冲刺", s.gears.Selected && s.gears.Gear == Gear.Slow && !s.gears.Accelerating, s);

            s = new Sim().Guide(0.3f, Head + Vector3.left).Back().Wait(0.5f);
            Check("未选中：鼠标不引导，S 也不改变移动方式", !s.gears.Selected && s.gears.Gear == Gear.Park && s.Supine && Vector3.Angle(s.gears.Heading, Vector3.forward) < 1f && s.events.Count == 0, s);

            s = new Sim().Go();
            bool slow = s.gears.Gear == Gear.Slow && s.Supine && s.gears.Gait == Gait.SupineAlternate;
            s.Go();
            Check("选中后每按一下 W 升一档：停驻 → 慢游（仰姿交替）→ 巡航（俯身齐蹬）", slow && s.gears.Gear == Gear.Cruise && s.gears.Posture == Posture.Prone && s.gears.Gait == Gait.ProneTogether && s.Kicks == 0, s);

            s = new Sim(Gear.Cruise).Go().Wait(0.5f);
            Check("巡航再点 W：不升档，不蹬腿", s.gears.Gear == Gear.Cruise && s.events.Count == 0, s);

            s.Flip();
            bool sameCruise = s.Supine && s.gears.Gear == Gear.Cruise && s.gears.SpeedBL == s.settings.cruiseSpeedBL;
            s.maneuvering = true;
            s.Flip();
            sameCruise &= s.Supine;
            s.maneuvering = false;
            s.Flip();
            Check("水面巡航按 F 翻身不换档，翻身途中再按 F 不排队", sameCruise && !s.Supine
                && s.gears.Gear == Gear.Cruise && s.events.Count == 0, s);

            s = new Sim(Gear.Cruise).Flip().Dive().Flip().Under(moving: true).Flip();
            bool stillProne = !s.Supine && s.gears.Gait == Gait.ProneTogether;
            s.Under().Flip();
            stillProne &= !s.Supine && s.gears.Diving && s.gears.Gait == Gait.ProneTogether;
            s.Dive().Flip().Under(moving: true).Flip();
            stillProne &= !s.Supine && s.gears.Underwater && !s.gears.Diving;
            s.Under(false);
            Check("巡航仰泳入水转俯泳，下潜、定深、上浮时按 F 均不排队",
                stillProne && !s.Supine && s.gears.Gear == Gear.Cruise && s.gears.Gait == Gait.ProneTogether, s);
            s.Flip();
            Check("重新出水后再次按 F 可翻回仰泳", s.Supine && s.gears.Gait == Gait.SupineAlternate, s);

            s = new Sim(Gear.Slow) { speedBL = 0.8f }.HoldGo(0.6f);
            Check("慢游按住 W：只升到巡航，不冲刺", s.gears.Gear == Gear.Cruise && !s.gears.Accelerating, s);

            s = new Sim(Gear.Cruise) { speedBL = 1.2f }.Run(0.5f, go: true);
            bool kicking = s.gears.Gear == Gear.Sprint && s.gears.Accelerating && !s.gears.Dolphin && s.gears.Gait == Gait.ProneTogether && s.gears.SpeedBL == s.settings.sprintSpeedBL;
            s.speedBL = 1.85f;
            s.Run(0.1f, go: true);
            Check("巡航按住 W：加速，先俯身蹬腿，到冲刺速度后转海豚", kicking && s.gears.Dolphin && s.gears.Gait == Gait.Dolphin, s);
            s.Run(0.5f, go: true);
            Check("a held W entering Dolphin does not request a jump", s.Jumps == 0, s);
            s = InWave();
            s.point = Head + Quaternion.Euler(0f, 170f, 0f) * Vector3.forward;
            s.Run(0.2f, go: true);
            Check("a surface whip holds the Dolphin gait and keeps E eligible",
                s.gears.Gait == Gait.Dolphin && s.gears.JumpEligible, s);
            s.Run(0.2f, go: true, dive: true);
            Check("a submerged whip holds the same gait but cannot jump",
                s.gears.Diving && s.gears.Gait == Gait.Dolphin && !s.gears.JumpEligible, s);

            var right = new DolphinSwimCurve();
            var left = new DolphinSwimCurve();
            var unassisted = new ForepawTurn(2f, 0f, 0f, 0.95f);
            right.Seed(Vector3.forward, 0f, 0f);
            left.Seed(Vector3.forward, 0f, 0f);
            Vector3 rightAim = Quaternion.Euler(0f, 170f, 0f) * Vector3.forward;
            Vector3 rightSpan = Vector3.zero, leftSpan = Vector3.zero;
            float dip = 0f, bank = 0f, bend = 0f;
            for (int i = 0; i < 260; i++)
            {
                rightSpan += right.Step(rightAim, 0.02f, 1f, unassisted);
                leftSpan += left.Step(new Vector3(-rightAim.x, 0f, rightAim.z), 0.02f, 1f, unassisted);
                dip = Mathf.Min(dip, right.OffsetBL.y);
                bank = Mathf.Max(bank, right.BankDeg);
                bend = Mathf.Max(bend, right.CurvatureBL);
            }
            CheckDemand("Dolphin ribbon mirrors bends, banks inside, and settles the Coil",
                Vector3.Distance(rightSpan, new Vector3(-leftSpan.x, leftSpan.y, leftSpan.z)) < 0.001f
                    && dip < -0.13f && bank > 31f && bend <= 1.0001f * unassisted.CurvatureLimit
                    && Vector3.Angle(right.Heading, rightAim) < 3f && right.OffsetBL == Vector3.zero,
                $"Coil dip {dip:F3} BL, bank {bank:F1}°, maximum base curvature {bend:F3}/BL");
            right.Seed(Vector3.forward, 0.1f, 0f);
            bool stayedRight = true;
            for (int i = 0; i < 20; i++)
            {
                right.Step(Quaternion.Euler(0f, i % 2 == 0 ? -179f : 179f, 0f) * Vector3.forward, 0.02f, 0f);
                stayedRight &= right.CurvatureBL > 0f && right.OffsetBL == Vector3.zero;
            }
            CheckDemand("Dolphin keeps its chosen side across ±180° and suppresses Coil at the floor",
                stayedRight, $"last curvature {right.CurvatureBL:F3}/BL");

            var wholeStep = new DolphinSwimCurve();
            var splitStep = new DolphinSwimCurve();
            wholeStep.Step(rightAim, 0.02f, 1f, unassisted);
            splitStep.Step(rightAim, 0.01f, 1f, unassisted);
            splitStep.Step(rightAim, 0.01f, 1f, unassisted);
            float headingDelta = Vector3.Distance(wholeStep.Heading, splitStep.Heading);
            CheckDemand("Surface yaw integrates the same saturated turn across substep boundaries",
                headingDelta < 0.00002f, $"heading vector delta {headingDelta:E2}");

            var power = new ForepawTurn(2f, 1f, 0f, 0.95f);
            var carry = new ForepawTurn(2f, 1f, 1f, 0.95f);
            var gainOff = new ForepawTurn(2f, 1f, 0f, 0f);
            var fineAim = Quaternion.Euler(0f, 9f, 0f) * Vector3.forward;
            var free = new DolphinSwimCurve();
            var pressing = new DolphinSwimCurve();
            var loaded = new DolphinSwimCurve();
            free.Step(fineAim, 0.2f, 1f, unassisted);
            pressing.Step(fineAim, 0.2f, 1f, power);
            loaded.Step(fineAim, 0.2f, 1f, carry);
            bool fine = pressing.CurvatureBL > free.CurvatureBL * 1.3f && loaded.CurvatureBL == free.CurvatureBL;
            free = pressing = loaded = default;
            free.Step(rightAim, 0.7f, 1f, unassisted);
            pressing.Step(rightAim, 0.7f, 1f, power);
            loaded.Step(rightAim, 0.7f, 1f, carry);
            CheckDemand("Wet forepaw power tightens small and large turns; carrying masks power and deepens bank",
                fine && pressing.CurvatureBL > 1.5f * free.CurvatureBL && loaded.CurvatureBL == free.CurvatureBL
                    && loaded.BankDeg > free.BankDeg && pressing.BankDeg < free.BankDeg
                    && gainOff.CurvatureLimit == unassisted.CurvatureLimit && gainOff.Response == unassisted.Response,
                $"radius power/free/loaded {1f / pressing.CurvatureBL:F2}/{1f / free.CurvatureBL:F2}/{1f / loaded.CurvatureBL:F2} BL; "
                    + $"bank {pressing.BankDeg:F1}/{free.BankDeg:F1}/{loaded.BankDeg:F1}°");

            s = new Sim(Gear.Cruise) { speedBL = 1.2f }.Run(0.5f, go: true).Run(1.5f, go: true);
            Check("按住一直到不了冲刺速度：dolphinAfter 秒后也转海豚", s.gears.Dolphin, s);

            s = new Sim(Gear.Cruise) { speedBL = 1.2f }.HoldGo(0.6f).Wait(0.5f);
            Check("没到海豚就松开 W：继续俯身巡航", s.gears.Gear == Gear.Cruise && s.Kicks == 0, s);

            s = InWave().Jump();
            Check("海豚泳中按住 W 并点一下 E：只发布一次 Jump",
                s.Jumps == 1 && s.Kicks == 0 && s.gears.Accelerating &&
                s.gears.SpeedBL == s.settings.sprintSpeedBL, s);

            s = InWave();
            bool jumpReadyWhileHeld = s.gears.JumpEligible;
            s.LetGo();
            Check("起跳光圈资格只在海豚泳且 W 仍按住时保持",
                jumpReadyWhileHeld && !s.gears.JumpEligible, s);

            s = InWave().Run(0.5f, go: true, jump: true);
            Check("E 一直按住不会重复触发 Jump",
                s.Jumps == 1 && s.gears.Accelerating && s.gears.Dolphin, s);

            s = InWave().LetGo().Jump(holdGo: false);
            Check("松开 W 后点 E 不起跳，E 不会代替前进输入", s.Jumps == 0, s);

            s = new Sim(Gear.Cruise) { speedBL = 1.2f }.Run(0.5f, go: true);
            s.Jump();
            bool earlyPressSpent = s.Jumps == 0 && !s.gears.Dolphin;
            s.speedBL = 1.9f;
            s.Run(0.1f, go: true);
            bool enteredWaveWithoutQueuedJump = s.gears.Dolphin && s.Jumps == 0;
            s.Jump();
            Check("进入海豚泳前点 E 会作废，不排队；进入后须重新点 E",
                earlyPressSpent && enteredWaveWithoutQueuedJump && s.Jumps == 1, s);

            s = InWave().Run(Frame, go: true, dive: true, jump: true);
            Check("同一帧按 E 和空格时下潜优先，不发布 Jump",
                s.Jumps == 0 && s.Dives == 1 && s.gears.Diving, s);

            s = InWave().LetGo();
            s.speedBL = 1.2f;
            s.Wait(1f);
            bool cruising = s.gears.Gear == Gear.Cruise && s.gears.Posture == Posture.Prone;
            s.Jump().Wait(0.5f);
            Check("松开 W 并慢出海豚泳后，W+E 也必须重新进入海豚泳才能起跳",
                cruising && s.Jumps == 0, s);

            s = InWave().LetGo().Back();
            Check("水面海豚泳点 S：走翻身曲线进入普通仰泳",
                s.gears.Gear == Gear.Slow && s.gears.Gait == Gait.SupineAlternate && s.Supine
                && !s.gears.Dolphin && s.gears.Selected && !s.gears.Braking, s);
            s.Go();
            Check("海豚泳点 S 翻成普通仰泳后，W 仍能回到俯泳巡航", s.gears.Gait == Gait.ProneTogether && !s.Supine, s);

            s = InWave().Run(0.1f, go: true, back: true).Run(0.5f, go: true);
            Check("水面海豚泳点 S 时仍按着 W：不再次加速或排队起跳",
                s.Supine && !s.gears.Accelerating && !s.gears.JumpEligible && s.Jumps == 0, s);
            s = InWave().Run(0.5f, go: true, back: true);
            Check("水面海豚泳长按 S：仍然停车并解除选中",
                s.gears.Gear == Gear.Park && s.gears.Braking && !s.gears.Selected && s.Supine, s);
            s = InWave();
            s.underwater = true;
            s.Run(.6f, go: true, back: true);
            Check("水下海豚泳按住 S 不打断 W", s.gears.Gait == Gait.Dolphin && s.gears.Accelerating
                && !s.gears.Braking && !s.gears.JumpEligible, s);
            s = InWave();
            s.jumping = true;
            s.Run(0.1f, go: true, back: true);
            s.jumping = false;
            s.Run(0.4f, go: true, back: true).LetGo();
            Check("跳跃中按 S：这一按作废，落水后不会补刹车或翻身",
                s.gears.Gait == Gait.Dolphin && !s.gears.Braking && !s.Supine, s);

            s = new Sim(Gear.Cruise).Back();
            bool down = s.gears.Gear == Gear.Slow && s.Supine && s.gears.Selected;
            s.Back();
            bool parked = s.gears.Gear == Gear.Park && s.gears.Selected;
            s.Back();
            Check("S 点按：每下降一档，退出巡航翻回仰姿；停驻再点解除选中", down && parked && !s.gears.Selected && s.gears.Gear == Gear.Park && s.Supine, s);

            s = new Sim(Gear.Cruise) { keyEvents = false }.Run(0.05f, back: true).Run(Frame).Run(0.05f, back: true).LetGo().Wait(.15f);
            Check("按着 S 闪断一帧（只是轮询掉了一帧，键盘没报再按下）：仍算一下，只降一档到仰泳", s.gears.Gear == Gear.Slow && s.gears.Selected && s.events.Count == 1, s);

            s = new Sim(Gear.Cruise).Run(0.5f, back: true);
            bool braking = s.gears.Braking && s.gears.Gear == Gear.Park && !s.gears.Selected && s.gears.SpeedBL == 0f;
            s.LetGo();
            Check("S 按住：急停到停驻并解除选中，回到仰姿；松开结束刹水", braking && !s.gears.Braking && s.Supine, s);

            s = new Sim(Gear.Cruise).Run(0.5f, back: true).LetGo().Go().Wait(0.3f);
            Check("急停解除后一次 W 恢复仰泳", s.gears.Selected && s.gears.Gear == Gear.Slow && s.Supine, s);

            s = new Sim(Gear.Slow);
            s.Guide(0.5f * s.settings.headLead, Head + Vector3.left);
            bool headFirst = s.gears.Selected && Vector3.Angle(s.gears.Heading, Vector3.left) < 1f && Vector3.Angle(s.gears.BodyHeading, Vector3.forward) < 1f && s.gears.AimBlend == 1f;
            s.Wait(s.settings.headLead);
            Check("选中后光标即引导点：头先朝它，身体晚 headLead 跟上，不改档",
                headFirst && Vector3.Angle(s.gears.BodyHeading, Vector3.left) < 1f && s.gears.AimPoint == Head + Vector3.left && s.gears.Gear == Gear.Slow, s);

            s = new Sim().Lookout().Guide(0.3f, Head + Vector3.left);
            s.Back().Guide(s.settings.aimFade + 0.05f, Head + Vector3.right);
            Check("停驻点 S 解除选中：瞄准淡出，光标不再引导", !s.gears.Selected && s.gears.AimBlend == 0f && Vector3.Angle(s.gears.Heading, Vector3.left) < 1f, s);

            s = new Sim().Go().Back().Guide(1f, Head + Vector3.left);
            Check("选中静止时保持躺平，鼠标不拖着身体转向", s.Supine && !s.gears.Upright && s.gears.SpeedBL == 0f
                && Vector3.Angle(s.gears.BodyHeading, Vector3.forward) < 1f, s);
            s.Lookout().Guide(.3f, Head + Vector3.left);
            Check("瞭望时大角度转弯带一点漂移", s.gears.SpeedBL == s.settings.parkDriftBL, s);

            s.Back();
            Check("灰圈解除选中后若身体尚未转正：保留一点漂移完成自然转向", !s.gears.Selected && s.gears.SpeedBL == s.settings.parkDriftBL, s);

            s = new Sim().Dive().Under().Guide(0.2f, Head + Vector3.left);
            Check("未选中时直接下潜也可巡航转向", s.gears.Selected && s.gears.Guided
                && s.gears.Gear == Gear.Cruise && Vector3.Angle(s.gears.Heading, Vector3.left) < 1f, s);

            s = new Sim(Gear.Slow).Run(0.3f, onOtter: true);
            Check("选中后光标在海獭上（光圈内）：不引导，朝向不变", Vector3.Angle(s.gears.Heading, Vector3.forward) < 1f && s.events.Count == 0, s);

            s = new Sim(Gear.Slow).Guide(0.3f, Head + Vector3.left);
            s.head = Head + new Vector3(0.3f, 0f, 0.2f);
            s.Run(0.3f, onOtter: true);
            Check("光标移进光圈：视为无输入，不画箭头，朝向停在最后一个箭头方向；头和脊柱沿它看，瞄准点跟着海獭走，不钉在圈边",
                s.gears.Selected && !s.gears.Guided && Vector3.Angle(s.gears.Heading, Vector3.left) < 1f && Vector3.Angle(s.gears.BodyHeading, Vector3.left) < 1f &&
                (s.gears.AimPoint - (s.head + Vector3.left)).magnitude < 1e-4f, s);

            s = InWave();
            s.airborne = true;
            s.Jump().Wait(0.5f);
            Check("空中按 E 作废", s.Jumps == 0, s);

            s = InWave().LetGo();
            s.speedBL = s.settings.cruiseSpeedBL;
            s.settings.jumpGrace = 0.25f;
            s.Wait(0.25f).Jump();
            Check("海豚泳宽限到期后按 W+E 不发布失效 Jump", s.Jumps == 0 && s.gears.Gait != Gait.Dolphin, s);

            s = InWave().LetGo();
            s.airborne = true;
            s.Run(0.1f, go: true);
            s.airborne = false;
            s.Run(0.4f, go: true);
            Check("W pressed airborne is consumed even if its hold begins after landing", s.Jumps == 0 && !s.gears.Accelerating, s);

            s = InWave();
            s.postureManeuver = true;
            s.Jump();
            Check("姿态衔接中的当前可起跳海豚泳仍发布一次 E Jump",
                s.Jumps == 1, s);

            s = InWave().Under(false, moving: true).Jump();
            Check("下潜或上浮过渡中按 E 不起跳且不排队", s.Jumps == 0, s);

            s = InWave().Jump();
            int jumpsBeforeRecovery = s.Jumps;
            s.jumping = true; // in the water again, but still recovering
            s.Jump().Dive();
            s.jumping = false;
            s.Wait(0.3f);
            Check("恢复曲线中按 E 和空格都作废且不延迟触发",
                jumpsBeforeRecovery > 0 && s.Jumps == jumpsBeforeRecovery && s.Dives == 0, s);

            s = new Sim(Gear.Cruise) { speedBL = 1.2f }.Dive().Wait(0.5f);
            Check("巡航按空格：扎猛子下潜一次，松开不上浮", s.gears.Diving && s.Dives == 1 && s.Surfacings == 0 && s.gears.Posture == Posture.Prone && s.gears.Gear == Gear.Cruise, s);

            s = new Sim(Gear.Slow).Dive();
            bool rolling = s.gears.Diving && s.gears.Posture == Posture.Prone && s.gears.Gait == Gait.ProneTogether && s.gears.Gear == Gear.Cruise;
            s.Under();
            Check("慢速仰泳按空格即升巡航并翻成俯泳", rolling && s.gears.Gear == Gear.Cruise && s.gears.Gait == Gait.ProneTogether, s);

            s = new Sim(Gear.Cruise);
            s.settings.surfaceProneCruiseSpeedBL = 1.52f;
            float pronePace = s.Wait(Frame).gears.SpeedBL;
            s.Run(.1f, back: true, dive: true).LetGo().Under(moving: true).Back();
            Check("空格与 S 同帧或下潜途中点 S 不降档", s.gears.Gear == Gear.Cruise && s.gears.Selected
                && s.gears.SpeedBL == s.settings.diveSpeedBL && !s.events.Any(e => e.kind == ControlEventKind.Shift), s);
            s.Under().Back().Run(.6f, back: true);
            Check("定深点按及长按 S 不停车，沿用水面俯泳速度", s.gears.SpeedBL == pronePace
                && s.gears.Selected && !s.gears.Braking && s.gears.Gait == Gait.ProneTogether, s);
            s.LetGo().Run(.4f, go: true);
            Check("水下按住 W 进入海豚泳", s.gears.Gait == Gait.Dolphin && s.gears.SpeedBL == s.settings.sprintSpeedBL, s);
            s.speedBL = s.settings.sprintSpeedBL;
            s.LetGo();
            Check("水下松 W 直接回到俯泳巡航", s.gears.Gait == Gait.ProneTogether && s.gears.SpeedBL == pronePace, s);
            s.Dive().Under(moving: true).Run(.1f, back: true);
            s.underwater = s.divingOrSurfacing = false;
            s.Run(.5f, back: true).LetGo();
            Check("上浮时开始的 S 长按不在出水后补刹车", !s.gears.Braking && s.gears.Selected
                && s.gears.Gear == Gear.Cruise && !s.Supine, s);
            s.Back();
            Check("出水后新按一次 S 即可仰泳", s.gears.Gear == Gear.Slow && s.Supine, s);

            s = new Sim().Run(.5f, back: true).Run(.1f, back: true, dive: true).LetGo().Under();
            Check("从刹停直接潜水清除刹车并恢复巡航", s.gears.Selected && !s.gears.Braking && s.gears.Gear == Gear.Cruise, s);
            s = new Sim(Gear.Slow).Run(.5f, go: true).Run(.1f, go: true, dive: true);
            Check("从慢档按住 W 再入水，无需重按也可海豚泳", s.gears.Diving && s.gears.Gait == Gait.Dolphin, s);

            s = new Sim(Gear.Cruise).Run(0.6f, dive: true);
            bool deeper = s.gears.Diving && s.gears.Descending;
            s.LetGo();
            Check("按住空格下潜：按满 holdTime 起继续往下，松开保持深度、不上浮", deeper && s.gears.Diving && !s.gears.Descending && s.Surfacings == 0, s);

            s = new Sim(Gear.Cruise).Dive().Under().HoldDive(0.6f);
            deeper = s.gears.Descending;
            s.LetGo();
            Check("水下按住空格：继续下潜，松开保持当前深度", deeper && !s.gears.Descending && s.gears.Diving && s.Surfacings == 0, s);

            s = new Sim(Gear.Slow).Dive().Under().Dive();
            bool rising = s.Surfacings == 1 && !s.gears.Diving && s.gears.Posture == Posture.Prone;
            s.Under(false);
            Check("水下点空格：上浮；出水后仍是巡航俯身", rising && !s.Supine && s.gears.Gear == Gear.Cruise, s);

            s = new Sim(Gear.Cruise).Dive().Under().Dive().Under(moving: true).Dive();
            Check("上浮途中再点空格：重新下潜", s.gears.Diving && s.Dives == 2 && s.Surfacings == 1, s);

            s = InWave().Run(.1f, go: true, dive: true);
            s.underwater = true;
            s.Run(.5f, go: true, jump: true);
            Check("水下海豚段按住 W 并点 E：不起跳", s.Jumps == 0 && s.gears.Dolphin && s.gears.Gait == Gait.Dolphin, s);

            s = InWave().LetGo();
            s.airborne = true;
            s.Dive().Wait(0.3f);
            Check("空中按空格作废", s.Dives == 0 && !s.gears.Diving, s);

            var demandSettings = new DemandSettings();
            var demandLayer = new DemandLayer();
            var body = new BodyState { forward = Vector3.forward, right = Vector3.right, surge = 1.6f };
            var parameters = new BodyParameters { bodyLength = 1f, mass = 1f, yawInertia = 1f };
            var intent = new LocomotionIntent
            {
                gear = Gear.Sprint, gait = Gait.ProneTogether, posture = Posture.Prone,
                heading = Vector3.forward, requestedSpeed = body.surge,
            };
            demandLayer.Reset(body);
            float proneForce = demandLayer.Step(demandSettings, intent, body, parameters,
                10f, demandSettings.proneKickSpeedBL, 2f, 0.02f).surgeForce;
            intent.gait = Gait.Dolphin;
            float firstDolphinForce = demandLayer.Step(demandSettings, intent, body, parameters,
                10f, demandSettings.dolphinKickSpeedBL, 2f, 0.02f).surgeForce;
            float latestForce = firstDolphinForce;
            for (int i = 0; i < 60; i++)
                latestForce = demandLayer.Step(demandSettings, intent, body, parameters,
                    10f, demandSettings.dolphinKickSpeedBL, 2f, 0.02f).surgeForce;
            float settledForce = 2f * body.surge / demandSettings.dolphinKickSpeedBL;
            CheckDemand("进入海豚泳时蹬力随泳姿过渡，不在一个物理帧内骤降",
                Mathf.Abs(firstDolphinForce - proneForce) < 0.05f * 2f
                && Mathf.Abs(latestForce - settledForce) < 0.02f * 2f,
                $"prone {proneForce:F3} N, first dolphin {firstDolphinForce:F3} N, settled {latestForce:F3}/{settledForce:F3} N");

            lines.Insert(0, $"# controls self-test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {lines.Count - failed}/{lines.Count} pass");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(Path.Combine("Logs", "Controls_SelfTest.txt"), lines);
            Debug.Log($"[ControlsSelfTest] {lines.Count - 1 - failed}/{lines.Count - 1} pass, see Logs/Controls_SelfTest.txt");
            if (failed != 0) throw new System.InvalidOperationException($"{failed} controls checks failed");
        }
    }
}
