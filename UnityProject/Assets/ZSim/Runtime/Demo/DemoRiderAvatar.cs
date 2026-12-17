#nullable enable
using UnityEngine;
using ZSim.Core.Garage;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Placeholder rider built from primitives by the scene builder (the modular avatar comes
    /// later): the wheel pivots roll with the road speed, the crank turns with the cadence, the legs follow the
    /// pedals and the arms the bars through a two-bone solve, and the body bobs a little. The wheel pivots are empty
    /// transforms whose children carry the geometry, so rolling is a plain rotation about the pivot's local X axis
    /// (the axle) and the wheels keep their lateral orientation while they turn.
    /// </summary>
    public sealed class DemoRiderAvatar : MonoBehaviour
    {
        public const float WheelDiameterM = 0.70f;

        [Header("Moving parts")]
        [SerializeField] private Transform? frontWheelPivot;
        [SerializeField] private Transform? rearWheelPivot;
        [SerializeField] private Transform? crankPivot;
        [SerializeField] private Transform? body;
        [SerializeField] private float bodyRestY = 0.95f;
        [SerializeField] private float bobAmplitudeM = 0.008f;

        [Header("Limbs (capsules placed between anchors by a two-bone solve)")]
        [SerializeField] private Limb leftLeg;
        [SerializeField] private Limb rightLeg;
        [SerializeField] private Limb leftArm;
        [SerializeField] private Limb rightArm;

        [Header("Fit (set at ride start by RiderDresser.Dress; serialized so copies keep it)")]
        [SerializeField, HideInInspector] private bool pivotsAtHips;
        [SerializeField, HideInInspector] private Vector3 hipPivotLocal;
        [SerializeField, HideInInspector] private Vector2 bodyRestXZ;
        [SerializeField, HideInInspector] private float baseLeanDeg;

        [Header("Bike (set by BikeBuilder.Wear; serialized so copies keep it)")]
        [SerializeField, HideInInspector] private string bikeFrame = string.Empty;
        [SerializeField, HideInInspector] private int bikeColour;
        [SerializeField, HideInInspector] private string bikeWheels = string.Empty;
        [SerializeField, HideInInspector] private string bikeTyres = string.Empty;
        [SerializeField, HideInInspector] private float bikeHeightM;
        [SerializeField, HideInInspector] private int bikeBottles;
        [SerializeField, HideInInspector] private float bikeLiftM;
        [SerializeField, HideInInspector] private float rollingDiameterM = WheelDiameterM;

        private BikeLook? bike;
        private float wheelAngle;
        private float crankAngle;

        /// <summary>
        /// Fits the rider to the bike: the body's rest height, the point between the hips
        /// the upper body leans and rocks about (so the hips stay on the saddle whatever the lean), a forward lean every rider has,
        /// and the direction the knees point.
        /// </summary>
        public void Fit(float restHeightM, float restZ, Vector3 hipCentreInBody, float leanDeg, Vector3 leftKneePole, Vector3 rightKneePole)
        {
            bodyRestY = restHeightM;
            if (body != null && !pivotsAtHips)
            {
                // Once only: a refit (an NPC avatar taken by another rider) must not take the rocked body as its rest.
                bodyRestXZ = new Vector2(body.localPosition.x, body.localPosition.z);
            }

            // How far forward the body sits follows the saddle on the bike's seat tube.
            bodyRestXZ.y = restZ;
            hipPivotLocal = hipCentreInBody;
            pivotsAtHips = true;
            baseLeanDeg = leanDeg;
            leftLeg.PoleLocal = leftKneePole;
            rightLeg.PoleLocal = rightKneePole;
        }

        /// <summary>Where the elbows point, in the rider's frame (down and out on drops, out on a flat bar, down onto the pads).</summary>
        public void SetArmPoles(Vector3 left, Vector3 right)
        {
            leftArm.PoleLocal = left;
            rightArm.PoleLocal = right;
        }

        /// <summary>The bike the rider rides and how far the wheels lift it over the frame's own axles.</summary>
        public void SetBike(BikeLook look, float liftM)
        {
            bike = look;
            bikeFrame = look.FrameId;
            bikeColour = look.FrameColourIndex;
            bikeWheels = look.WheelsId;
            bikeTyres = look.TyresId;
            bikeHeightM = (float)look.HeightM;
            bikeBottles = look.Bottles;
            bikeLiftM = liftM;
            rollingDiameterM = (float)look.WheelDiameterM;
        }

        /// <summary>The rider's bike, or null before one is worn (a copy of the rider makes it again from the ids).</summary>
        public BikeLook? Bike
        {
            get
            {
                if (bike == null && !string.IsNullOrEmpty(bikeFrame))
                {
                    var config = new AvatarConfig { Frame = bikeFrame, FrameColour = bikeColour, Wheels = bikeWheels, Tyres = bikeTyres, Bottles = bikeBottles };
                    bike = BikeLook.For(config, ItemCatalog.BuiltIn, bikeHeightM);
                }

                return bike;
            }
        }

        /// <summary>How far the wheels' own size lifts the bike over its frame's axles, m.</summary>
        public float BikeLiftM => bikeLiftM;

        /// <summary>The wheels' outer diameter, m: they roll at this size.</summary>
        public float RollingDiameterM => rollingDiameterM;

        /// <summary>
        /// The segment lengths and girths of a body (<c>BodyMeasures</c>): the solve places the limb bones
        /// at these sizes, and the skinned body follows their scale.
        /// </summary>
        public void SetLimbSizes(float thighM, float shinM, float thighRadiusM, float calfRadiusM, float upperArmM, float forearmM, float upperArmRadiusM, float forearmRadiusM)
        {
            SetSizes(ref leftLeg, thighM, shinM, thighRadiusM, calfRadiusM);
            SetSizes(ref rightLeg, thighM, shinM, thighRadiusM, calfRadiusM);
            SetSizes(ref leftArm, upperArmM, forearmM, upperArmRadiusM, forearmRadiusM);
            SetSizes(ref rightArm, upperArmM, forearmM, upperArmRadiusM, forearmRadiusM);
        }

        private static void SetSizes(ref Limb limb, float upper, float lower, float upperRadius, float lowerRadius)
        {
            limb.UpperLengthM = upper;
            limb.LowerLengthM = lower;
            limb.UpperRadiusM = upperRadius;
            limb.LowerRadiusM = lowerRadius;
        }

        /// <summary>
        /// The pose at a crank angle with the body at rest (no bob, no rock): the bind pose of the skinned body and the review
        /// pictures. The wheels are left as they are.
        /// </summary>
        public void PoseAt(float crankDeg)
        {
            crankAngle = crankDeg;
            if (crankPivot != null)
            {
                crankPivot.localRotation = Quaternion.AngleAxis(crankAngle, Vector3.right);
            }

            if (body != null)
            {
                Quaternion turn = Quaternion.Euler(TuckDeg + baseLeanDeg, 0f, 0f);
                Vector3 rest = new Vector3(bodyRestXZ.x, bodyRestY, bodyRestXZ.y);
                body.localPosition = pivotsAtHips ? rest + hipPivotLocal - (turn * hipPivotLocal) : new Vector3(body.localPosition.x, bodyRestY, body.localPosition.z);
                body.localRotation = turn;
            }

            Solve(in leftLeg);
            Solve(in rightLeg);
            Solve(in leftArm);
            Solve(in rightArm);
        }

        /// <summary>The body's height over the rider's root at rest, m.</summary>
        public float BodyRestY => bodyRestY;

        /// <summary>The legs as solved (tests): hip or knee or ankle positions come from the limb's capsules.</summary>
        public Limb LeftLeg => leftLeg;

        /// <summary>The right leg as solved (tests).</summary>
        public Limb RightLeg => rightLeg;

        /// <summary>The right arm as solved (tests).</summary>
        public Limb RightArm => rightArm;

        /// <summary>The left arm as solved.</summary>
        public Limb LeftArm => leftArm;

        /// <summary>Extra forward lean of the body over the fit's, degrees (tests; the bike's bar sets the lean).</summary>
        public float TuckDeg { get; set; }

        /// <summary>
        /// 0 to 1: how far the right hand has left the bars to wave (traffic waves when the rider overtakes it); the
        /// hand swings side to side above the shoulder at full wave.
        /// </summary>
        public float Wave { get; set; }

        /// <summary>The crank's angle now, degrees (tests: the legs stand still while the ride is paused).</summary>
        public float CrankAngle => crankAngle;

        /// <summary>The wheels' angle now, degrees (tests: the wheels stand still while the ride is paused).</summary>
        public float WheelAngle => wheelAngle;

        [System.Serializable]
        public struct Limb
        {
            /// <summary>Hip or shoulder anchor (moves with the body).</summary>
            public Transform? Root;
            /// <summary>Pedal or hand anchor (the pedals turn with the crank).</summary>
            public Transform? End;
            /// <summary>Where the limb actually ends relative to the anchor, in the rider's frame (the ankle sits above the pedal spindle).</summary>
            public Vector3 EndOffsetLocal;
            public Transform? Upper;
            public Transform? Lower;
            /// <summary>Shoe with its pedal body, or the glove: placed on the anchor, level with the rider.</summary>
            public Transform? Tip;
            public float UpperLengthM;
            public float LowerLengthM;
            public float UpperRadiusM;
            public float LowerRadiusM;
            /// <summary>Direction the knee or elbow points, in the rider's frame.</summary>
            public Vector3 PoleLocal;
        }

        /// <summary>
        /// Rolls the wheels, turns the crank and pedals; with <paramref name="limbs"/> false (a rider far from the camera)
        /// the body and the arms are left where they are and only the legs follow the pedals (distant riders
        /// with still legs read as blobs).
        /// </summary>
        public void SetMotion(float speedMps, float cadenceRpm, float deltaTime, bool limbs = true)
        {
            float wheelDegrees = speedMps / (Mathf.Max(0.3f, rollingDiameterM) * Mathf.PI) * 360f * deltaTime;
            wheelAngle = (wheelAngle + wheelDegrees) % 360f;
            crankAngle = (crankAngle + cadenceRpm / 60f * 360f * deltaTime) % 360f;
            Quaternion rolling = Quaternion.AngleAxis(wheelAngle, Vector3.right);
            if (frontWheelPivot != null)
            {
                frontWheelPivot.localRotation = rolling;
            }

            if (rearWheelPivot != null)
            {
                rearWheelPivot.localRotation = rolling;
            }

            if (crankPivot != null)
            {
                crankPivot.localRotation = Quaternion.AngleAxis(crankAngle, Vector3.right);
            }

            if (!limbs)
            {
                Solve(in leftLeg);
                Solve(in rightLeg);
                return;
            }

            if (body != null)
            {
                float bob = Mathf.Sin(crankAngle * 2f * Mathf.Deg2Rad) * bobAmplitudeM;
                // The shoulders rock over the pushing leg, more at a hard, slow cadence than when spinning.
                float effort = cadenceRpm > 1f ? Mathf.Clamp01(1.4f - cadenceRpm / 110f) : 0f;
                float rock = Mathf.Sin(crankAngle * Mathf.Deg2Rad) * (0.8f + 1.8f * effort);
                Quaternion turn = Quaternion.Euler(TuckDeg + baseLeanDeg, rock * 0.5f, rock);
                if (pivotsAtHips)
                {
                    // Lean and rock about the hips: the hips stay on the saddle, the shoulders move.
                    Vector3 rest = new Vector3(bodyRestXZ.x, bodyRestY + bob, bodyRestXZ.y);
                    body.localPosition = rest + hipPivotLocal - (turn * hipPivotLocal);
                }
                else
                {
                    Vector3 p = body.localPosition;
                    body.localPosition = new Vector3(p.x, bodyRestY + bob, p.z);
                }

                body.localRotation = turn;
            }

            Solve(in leftLeg);
            Solve(in rightLeg);
            Solve(in leftArm);
            Solve(in rightArm, Wave);
        }

        /// <summary>Two-bone solve: the joint lies in the plane of root, end and the pole, where the two bone lengths meet.</summary>
        private void Solve(in Limb limb, float wave = 0f)
        {
            if (limb.Root == null || limb.End == null || limb.Upper == null || limb.Lower == null)
            {
                return;
            }

            Vector3 root = limb.Root.position;
            Vector3 end = limb.End.position + transform.TransformDirection(limb.EndOffsetLocal);
            if (wave > 0f)
            {
                // The waving hand: up beside the head, out to the side, swinging.
                float swing = Mathf.Sin(Time.time * 11f) * 0.12f;
                Vector3 waving = root + (transform.up * 0.5f) + (transform.right * (0.2f + swing)) + (transform.forward * 0.05f);
                end = Vector3.Lerp(end, waving, Mathf.Clamp01(wave));
            }
            Vector3 toEnd = end - root;
            float maxReach = limb.UpperLengthM + limb.LowerLengthM - 0.005f;
            float d = Mathf.Clamp(toEnd.magnitude, 0.05f, maxReach);
            Vector3 u = toEnd.normalized;
            Vector3 pole = transform.TransformDirection(limb.PoleLocal);
            Vector3 side = pole - Vector3.Dot(pole, u) * u;
            if (side.sqrMagnitude < 1e-6f)
            {
                side = Vector3.Cross(u, Vector3.right);
            }

            side.Normalize();
            float a = (limb.UpperLengthM * limb.UpperLengthM - limb.LowerLengthM * limb.LowerLengthM + d * d) / (2f * d);
            float h = Mathf.Sqrt(Mathf.Max(0f, limb.UpperLengthM * limb.UpperLengthM - a * a));
            Vector3 joint = root + u * a + side * h;
            Vector3 reachedEnd = root + u * d;
            PlaceCapsule(limb.Upper, root, joint, limb.UpperRadiusM);
            PlaceCapsule(limb.Lower, joint, reachedEnd, limb.LowerRadiusM);
            if (limb.Tip != null)
            {
                limb.Tip.SetPositionAndRotation(wave > 0f ? reachedEnd : limb.End.position, transform.rotation);
            }
        }

        /// <summary>A capsule primitive (2 units tall along Y) stretched between two world points; the parent must have unit scale.</summary>
        public static void PlaceCapsule(Transform capsule, Vector3 from, Vector3 to, float radius)
        {
            Vector3 dir = to - from;
            float length = Mathf.Max(dir.magnitude, 0.02f);
            capsule.SetPositionAndRotation((from + to) * 0.5f, Quaternion.FromToRotation(Vector3.up, dir / length));
            capsule.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
        }
    }
}
