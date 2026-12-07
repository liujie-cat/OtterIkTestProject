using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OtterLocomotion.Testing
{
    public partial class LocomotionTelemetry
    {
        public bool RequireJump { get; set; }
        public float? ExpectedJumpHeightBL { get; set; }
        public bool JumpChecksPassed { get; private set; }
        public bool JumpContactHeldRoute => jumpReport.contacts > 0 && jumpReport.contactRouteDelta <= ContactProgressTolerance;

        private const string JumpColumns = ",jumpActive,jumpStage,jumpFixedTime_s,jumpProgress_m,jumpTravelled_m,jumpApexBL,jumpApexDeclaredY_m"
            + ",jumpApexKnotY_m,jumpApexKnotVy_ms,jumpApexKnotTy,jumpChestY_m,jumpVy_ms,jumpTy,jumpPathError_m"
            + ",jumpWavePhase_cycles,jumpPhaseError_cycles,jumpPose,jumpWater,jumpTuckFL,jumpTuckFR,jumpTuckHL,jumpTuckHR"
            + ",jumpReroutes,jumpContacts,jumpLastContactProgressDelta_m,jumpSteer_deg,jumpTangentYaw_deg"
            + ",jumpSpineStep_deg,jumpTailStep_deg,jumpBoneStep_m,jumpEntryHead_s,jumpEntryChest_s,jumpEntryHips_s,jumpEntryTail_s";
        private const float SeamWindow = 0.12f;
        private const float ContactProgressTolerance = 1e-6f;
        private static readonly int JumpColumnCount = JumpColumns.Count(c => c == ',');

        private readonly JumpReport jumpReport = new JumpReport();
        private PathRider jumpRider;
        private PathRider.JumpObservation lastJump, takeoff;
        private bool haveJumpStep, haveJumpPose, haveEntryPose;
        private float lastPoseTime, releaseTime = float.NegativeInfinity, lastBeat, lastPhaseError, lastContactProgress;
        private float ordinarySwimTime;
        private float steerYaw, tangentYaw;
        private Transform[] entryBones, jumpBones;
        private int spineBoneCount;
        private Quaternion[] lastBoneRotations;
        private Vector3[] lastBonePositions;
        private Vector4 lastHeights;

        private bool HasJumpOutput => RequireJump || jumpReport.launches > 0;

        private sealed class JumpReport
        {
            public int requests, launches, releases, apexKnots, contacts, reroutes, poseFrames;
            public bool ordinarySwimming, steeredLeftInAir, steeredRightInAir;
            public readonly List<DolphinJumpStage> stages = new List<DolphinJumpStage>(4);
            public Vector4 entry = Vector4.one * -1f; // head, chest, hips, tail; -1 = not observed
            public float length, heightBL, launchY, declaredY, highestY, knotY, knotVy, knotTy;
            public float trackingError, contactRouteDelta, phaseError, finalProgress;
            public float poseWeightMax, waterWeightMax, streamlineMax;
            public float spineTurn, tailTurn, poseStep, releaseError, releaseVelocityAngle, seamChestStep, seamTangentStep, seamFlukeStep;
            public string spinePeakBone, tailPeakBone;
            public float spinePeakTime, tailPeakTime;
            public float steerAngle, tangentYaw, steerRate, steerAngleLimit, steerRateLimit;
            public int seamPoseFrames;
            public bool ordinarySeamTick;
        }

        private struct JumpFrame
        {
            public bool sampled, hasApex;
            public PathRider.JumpObservation step;
            public Vector3 apexKnot;
            public Vector4 entry, tuck;
            public float steerYaw, tangentYaw, phaseError, contactProgress;
            public float spineStep, tailStep, boneStep;
        }

        private void StartJumpRecording()
        {
            jumpRider = controls.GetComponent<PathRider>();
            if (jumpRider == null || !jumpRider.isActiveAndEnabled) return;
            jumpRider.JumpObserved += OnJumpObserved;
            var tailBones = OtterRig.TailBones(controls.transform);
            if (head != null && chest != null && hip != null && tailBones.Count > 0)
                entryBones = new[] { head, chest, hip, tailBones[tailBones.Count - 1] };
            Transform[] spineBones = jumpRider.composer?.decoupler?.spineJoints;
            if (spineBones == null || spineBones.Length == 0 || tailBones.Count == 0) return;
            var spine = spineBones.Where(b => b != null).ToArray();
            spineBoneCount = spine.Length;
            jumpBones = spine.Concat(tailBones).ToArray();
            lastBoneRotations = new Quaternion[jumpBones.Length];
            lastBonePositions = new Vector3[jumpBones.Length];
        }

        private void StopJumpRecording()
        {
            if (jumpRider != null) jumpRider.JumpObserved -= OnJumpObserved;
        }

        private void OnJumpObserved(PathRider.JumpObservation step)
        {
            if (!Recording) return;
            JumpReport j = jumpReport;
            if (step.launch)
            {
                j.launches++;
                j.stages.Clear();
                j.entry = -Vector4.one;
                j.length = brain != null ? brain.BodyLength : 0f;
                j.heightBL = step.heightBL;
                j.steerAngleLimit = step.steerLimit;
                j.steerRateLimit = step.steerRateLimit;
                j.launchY = j.highestY = step.chest.y;
                j.declaredY = step.apexY;
                takeoff = step;
                releaseTime = float.NegativeInfinity;
                ordinarySwimTime = lastPhaseError = lastContactProgress = steerYaw = 0f;
                j.ordinarySeamTick = false;
            }
            else if (!haveJumpStep) return;

            bool released = !step.active && lastJump.active;
            bool onRoute = step.active || released;
            float error = Vector3.Distance(step.route, step.chest);
            if (onRoute)
            {
                j.finalProgress = step.progress;
                j.trackingError = Mathf.Max(j.trackingError, error);
                j.highestY = Mathf.Max(j.highestY, step.chest.y);
                if (j.stages.Count == 0 || j.stages[j.stages.Count - 1] != step.stage) j.stages.Add(step.stage);
                j.poseWeightMax = Mathf.Max(j.poseWeightMax, step.pose);
                j.waterWeightMax = Mathf.Max(j.waterWeightMax, step.water);
                if (step.apexVisited && !lastJump.apexVisited)
                {
                    j.apexKnots++;
                    j.knotY = step.chest.y;
                    j.knotVy = step.velocity.y;
                    j.knotTy = step.tangent.y;
                }
                if (!step.launch)
                {
                    int contact = step.contacts - lastJump.contacts;
                    j.contacts += contact;
                    j.reroutes += step.reroutes - lastJump.reroutes;
                    if (contact > 0)
                    {
                        lastContactProgress = step.progress - lastJump.progress;
                        j.contactRouteDelta = Mathf.Max(j.contactRouteDelta, Mathf.Abs(lastContactProgress));
                    }
                }
                float launchYaw = Yaw(takeoff.heading);
                float yaw = Mathf.DeltaAngle(launchYaw, Yaw(step.heading));
                float change = Mathf.DeltaAngle(steerYaw, yaw);
                steerYaw = yaw;
                tangentYaw = Mathf.DeltaAngle(launchYaw, Yaw(step.tangent));
                j.steerAngle = Mathf.Max(j.steerAngle, Mathf.Abs(yaw));
                j.tangentYaw = Mathf.Max(j.tangentYaw, Mathf.Abs(tangentYaw));
                j.steerRate = Mathf.Max(j.steerRate, Mathf.Abs(change) / step.dt);
                if (step.stage == DolphinJumpStage.Airborne)
                {
                    j.steeredLeftInAir |= change < -0.05f;
                    j.steeredRightInAir |= change > 0.05f;
                }
            }
            if (released)
            {
                j.releases++;
                releaseTime = step.time;
                j.releaseError = error;
                j.releaseVelocityAngle = Vector3.Angle(step.velocity, step.tangent);
            }
            if (released || !onRoute && !j.ordinarySeamTick)
            {
                j.seamChestStep = Mathf.Max(j.seamChestStep, Vector3.Distance(lastJump.chest, step.chest));
                j.seamTangentStep = Mathf.Max(j.seamTangentStep, Vector3.Angle(lastJump.tangent, step.tangent));
                j.ordinarySeamTick |= !released;
            }
            if (onRoute || step.blending)
            {
                // Only solver-confirmed arc drives the wave during a jump; after handoff
                // compare against physical chest motion, not a render-step time estimate.
                float metres = onRoute ? (float)(step.travelled - takeoff.travelled)
                    : Vector3.Distance(lastJump.chest, step.chest);
                float expected = (onRoute ? takeoff.phase : lastJump.phase) + metres / step.stride;
                lastPhaseError = Mathf.Abs(Mathf.DeltaAngle(expected * 360f, step.phase * 360f)) / 360f;
                if (onRoute || step.time <= releaseTime + SeamWindow) j.phaseError = Mathf.Max(j.phaseError, lastPhaseError);
            }
            lastJump = step;
            haveJumpStep = true;
        }

        private JumpFrame RecordJumpFrame(float now, float dt, Gait gait, float speed, float beat)
        {
            JumpReport j = jumpReport;
            bool seam = j.releases > 0 && !lastJump.active && now <= releaseTime + SeamWindow;
            bool inJump = haveJumpStep && (lastJump.active || seam);
            var sample = new JumpFrame
            {
                sampled = haveJumpStep, step = lastJump, phaseError = lastPhaseError, contactProgress = lastContactProgress,
                hasApex = lastJump.apexVisited, apexKnot = new Vector3(j.knotY, j.knotVy, j.knotTy),
                steerYaw = steerYaw, tangentYaw = tangentYaw,
            };
            if (entryBones != null && water != null)
            {
                Vector4 heights = default;
                for (int i = 0; i < entryBones.Length; i++)
                {
                    heights[i] = entryBones[i].position.y - water.SurfaceY;
                    if (inJump && (lastJump.apexVisited || lastJump.stage >= DolphinJumpStage.Reentry) && haveEntryPose
                        && j.entry[i] < 0f && lastHeights[i] > 0f && heights[i] <= 0f)
                        j.entry[i] = Mathf.Lerp(lastPoseTime, now, lastHeights[i] / (lastHeights[i] - heights[i]));
                }
                haveEntryPose = true;
                lastHeights = heights;
            }
            if (jumpBones != null)
            {
                for (int i = 0; i < jumpBones.Length; i++)
                {
                    Quaternion rotation = jumpBones[i].rotation;
                    Vector3 position = jumpBones[i].position;
                    if (inJump && haveJumpPose)
                    {
                        float turn = Quaternion.Angle(lastBoneRotations[i], rotation);
                        if (i < spineBoneCount)
                        {
                            sample.spineStep = Mathf.Max(sample.spineStep, turn);
                            if (turn > j.spineTurn)
                            {
                                j.spineTurn = turn;
                                j.spinePeakBone = jumpBones[i].name;
                                j.spinePeakTime = now;
                            }
                        }
                        else
                        {
                            sample.tailStep = Mathf.Max(sample.tailStep, turn);
                            if (turn > j.tailTurn)
                            {
                                j.tailTurn = turn;
                                j.tailPeakBone = jumpBones[i].name;
                                j.tailPeakTime = now;
                            }
                        }
                        sample.boneStep = Mathf.Max(sample.boneStep, Vector3.Distance(lastBonePositions[i], position));
                    }
                    lastBoneRotations[i] = rotation;
                    lastBonePositions[i] = position;
                }
                if (inJump && haveJumpPose && spineBoneCount > 0)
                {
                    j.poseFrames++;
                    j.poseStep = Mathf.Max(j.poseStep, sample.boneStep);
                }
                haveJumpPose = true;
            }
            if (seam && animator != null)
            {
                j.seamPoseFrames++;
                j.seamFlukeStep = Mathf.Max(j.seamFlukeStep, Mathf.Abs(Mathf.DeltaAngle(lastBeat * 360f, beat * 360f)));
            }
            if (lastJump.active && animator != null)
            {
                for (int i = 0; i < OtterRig.LimbCount; i++)
                {
                    sample.tuck[i] = animator.JumpStreamline((LimbId)i);
                    j.streamlineMax = Mathf.Max(j.streamlineMax, sample.tuck[i]);
                }
            }
            if (j.releases > 0 && !lastJump.active && gait == Gait.ProneTogether && speed > 0.2f * j.length)
            {
                ordinarySwimTime += dt;
                j.ordinarySwimming |= ordinarySwimTime >= 0.15f;
            }
            else ordinarySwimTime = 0f;
            sample.entry = j.entry;
            lastPoseTime = now;
            lastBeat = beat;
            return sample;
        }

        private static void AppendJumpCsv(StringBuilder sb, in JumpFrame row, float t0)
        {
            if (!row.sampled)
            {
                sb.Append(",0").Append(',', JumpColumnCount - 1);
                return;
            }
            var f = row.step;
            sb.Append(f.active ? ",1," : ",0,").Append(f.active ? f.stage.ToString() : f.blending ? "Handoff" : "Released");
            Numbers(f.time - t0, f.progress, (float)f.travelled, f.heightBL, f.apexY);
            if (row.hasApex) Numbers(row.apexKnot.x, row.apexKnot.y, row.apexKnot.z);
            else sb.Append(",,,");
            Numbers(f.chest.y, f.velocity.y, f.tangent.y, Vector3.Distance(f.chest, f.route), f.phase, row.phaseError,
                f.pose, f.water, row.tuck.x, row.tuck.y, row.tuck.z, row.tuck.w);
            sb.Append(',').Append(f.reroutes).Append(',').Append(f.contacts);
            Numbers(row.contactProgress, row.steerYaw, row.tangentYaw, row.spineStep, row.tailStep, row.boneStep,
                EntryTime(row.entry.x, t0), EntryTime(row.entry.y, t0), EntryTime(row.entry.z, t0), EntryTime(row.entry.w, t0));

            void Numbers(params float[] values)
            {
                foreach (float value in values) sb.Append(',').Append(value.ToString("F6", CultureInfo.InvariantCulture));
            }
        }

        private static float EntryTime(float at, float t0) => at < 0f ? -1f : at - t0;

        private void AppendJumpReport(StringBuilder sb)
        {
            JumpReport j = jumpReport;
            if (!HasJumpOutput) return;
            bool activeAtEnd = jumpRider != null && jumpRider.JumpActive;
            float t0 = samples.Count > 0 ? samples[0].t : 0f;
            float bodyLength = Mathf.Max(1e-4f, j.length);
            float expectedY = j.launchY + j.heightBL * bodyLength;
            var stages = new[] { DolphinJumpStage.Launch, DolphinJumpStage.Airborne, DolphinJumpStage.Reentry, DolphinJumpStage.Recovery };

            sb.AppendLine($"\n# dolphin jump: {j.requests} request(s), {j.launches} launch(es), {j.releases} release(s); " +
                $"{string.Join(" -> ", j.stages)}, active at end={activeAtEnd}");
            sb.AppendLine($"  apex: configured {j.heightBL:F3} BL, launch {j.launchY:F6} m, declared/actual peak {j.declaredY:F6}/{j.highestY:F6} m, " +
                $"knot {j.knotY:F6} m with vy {j.knotVy:F6} m/s and tangent Y {j.knotTy:F6}");
            sb.AppendLine($"  path: {j.finalProgress:F5} m of route progress, max tracking error {j.trackingError:F6} m, " +
                $"{j.reroutes} reroute(s), {j.contacts} contact step(s), max contact route change {j.contactRouteDelta:F6} m");
            sb.AppendLine($"  entry time head/chest/hips/tail: {EntryTime(j.entry.x, t0):F4}/{EntryTime(j.entry.y, t0):F4}/" +
                $"{EntryTime(j.entry.z, t0):F4}/{EntryTime(j.entry.w, t0):F4} s from playback start");
            sb.AppendLine($"  peak pose/water/streamline weights: {j.poseWeightMax:F3}/{j.waterWeightMax:F3}/{j.streamlineMax:F3}; " +
                $"max spine {j.spineTurn:F2}° ({j.spinePeakBone} at {j.spinePeakTime - t0:F3} s), " +
                $"tail {j.tailTurn:F2}° ({j.tailPeakBone} at {j.tailPeakTime - t0:F3} s), frame motion {j.poseStep:F5} m");
            sb.AppendLine($"  handoff: path error {j.releaseError:F6} m, velocity vs tangent {j.releaseVelocityAngle:F3}°, " +
                $"chest step {j.seamChestStep:F5} m, tangent step {j.seamTangentStep:F2}°, render beat step {j.seamFlukeStep:F2}°; " +
                $"max wave arc/phase error {j.phaseError:F6} cycles");
            sb.AppendLine($"  steering: target/path yaw {j.steerAngle:F3}/{j.tangentYaw:F3}° (limit {j.steerAngleLimit:F1}°), " +
                $"{j.steerRate:F3}/{j.steerRateLimit:F1}°/s, changed left/right airborne={j.steeredLeftInAir}/{j.steeredRightInAir}");

            if (!RequireJump) return;
            int count = 0, passed = 0;
            void Expect(bool ok, string name)
            {
                count++;
                if (ok) passed++;
                sb.AppendLine($"  {(ok ? "PASS" : "FAIL")} jump: {name}");
            }

            Expect(j.requests == 1 && j.launches == 1 && j.stages.SequenceEqual(stages), "one W trigger and all four stages in order");
            Expect(j.apexKnots == 1 && (!ExpectedJumpHeightBL.HasValue || Mathf.Abs(j.heightBL - ExpectedJumpHeightBL.Value) < 1e-5f)
                && Mathf.Abs(j.declaredY - expectedY) <= 0.001f && Mathf.Abs(j.highestY - expectedY) <= 0.001f
                && Mathf.Abs(j.knotY - expectedY) <= 0.001f, "configured and actual apex match within 1 mm");
            Expect(j.apexKnots == 1 && Mathf.Abs(j.knotVy) <= 0.01f && Mathf.Abs(j.knotTy) <= 0.001f,
                "vertical velocity and tangent are near zero at the actual apex");
            Expect(j.launches == 1 && j.contacts == 0 && j.contactRouteDelta <= ContactProgressTolerance, "clean flight; no route progress spent on contact");
            Expect(j.entry.x >= 0f && j.entry.x < j.entry.y && j.entry.y < j.entry.z && j.entry.z < j.entry.w,
                "head, chest, hips, then tail cross the waterline");
            Expect(j.poseFrames > 1 && j.spineTurn < 18f && j.tailTurn < 24f && j.poseStep < 0.25f * bodyLength,
                "bounded rendered spine and tail motion per frame");
            Expect(j.releases == 1 && j.ordinarySeamTick && j.seamPoseFrames > 0 && j.trackingError <= 0.001f && j.releaseError <= 0.001f
                && j.releaseVelocityAngle < 1f && j.seamChestStep < 0.25f * bodyLength && j.seamTangentStep < 12f
                && j.phaseError < 0.002f && j.seamFlukeStep < 35f, "position, tangent and wave phase stay continuous at handoff");
            Expect(j.steeredLeftInAir && j.steeredRightInAir && j.tangentYaw > 0.5f
                && Mathf.Max(j.steerAngle, j.tangentYaw) <= j.steerAngleLimit + 0.02f && j.steerRate <= j.steerRateLimit + 0.02f,
                "midair steering affects the route within angle and per-fixed-step rate limits");
            Expect(j.releases == 1 && !activeAtEnd && j.ordinarySwimming, "jump relinquishes ownership and ordinary swimming resumes");
            JumpChecksPassed = passed == count;
            sb.AppendLine($"  jump checks: {passed}/{count} ({(JumpChecksPassed ? "GREEN" : "RED")})");
        }
    }
}
