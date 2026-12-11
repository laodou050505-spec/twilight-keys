using System.Collections.Generic;
using UnityEngine;
#if ENABLE_PICO_XR_SDK
using ByteDance.PICO.XR;
#endif

namespace Twilight
{
    /// <summary>
    /// 第四十二轮（PICO 反馈：交互思路和系统习惯不一致，建议贴合系统眼手交互范式）：全游戏统一的“看 + 捏”。
    /// 系统的规矩：看哪儿、哪儿有反应；拇指尖碰食指尖捏一下 = 点击（远近都行）；捏住不放拖 = 移动。
    ///
    /// 用法（每个可交互的界面每帧）：
    ///   float hv = TKEyeHand.Offer(this, key, 中心, 半宽向量, 半高向量);   // 报上一个可点的面，返回“现在是不是被看着”（0 / 1）
    ///   if (TKEyeHand.Click(this, key, out int hand)) …                  // 这一帧有一只手对着它捏了一下
    /// 本组件每帧最先跑（在手部输入之后）：用上一帧收集到的所有面选出被看着的那一个，再看哪只手刚捏上——
    /// 点击算给“开始捏的那一刻看着的东西”（眼睛已经移走 0.3 秒内也算，防止捏的时候视线先跑了）。
    /// 视线落在面外 2° 以内也算看着；已经被看着的面再多给 1.2° 粘性，相邻按钮之间不来回跳。
    /// 掌心朝着自己时捏合不算（那是 PICO 呼出系统菜单的手势）。
    /// 视线：PICO 眼动（拿不到就用头的朝向）。编辑器：SimGaze / SimClick。
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class TKEyeHand : MonoBehaviour
    {
        static TKEyeHand inst;
        public static TKEyeHand I
        {
            get
            {
                if (inst) return inst;
                inst = FindAnyObjectByType<TKEyeHand>();
                if (!inst && Application.isPlaying) inst = new GameObject("TKEyeHand").AddComponent<TKEyeHand>();
                return inst;
            }
        }

        public const float TolDeg = 2.0f, StickDeg = 1.2f, PinchOn = 0.018f, PinchOff = 0.032f, LookBack = 0.3f;

        struct Item { public object owner; public int key; public Vector3 c, hx, hy; public float dwell, direct; }
        readonly List<Item> offers = new(), last = new();
        object winOwner; int winKey; float winSince = -9f;
        object prevOwner; int prevKey; float prevUntil = -9f, prevLooked;
        object clickOwner; int clickKey, clickHand, clickFrame = -1;

        HandTapInput hands;
        Transform head;
        readonly bool[] pinching = new bool[2];
        readonly Vector3[] pinchPt = new Vector3[2];
        readonly int[] pinchDownFrame = { -1, -1 };

        /// <summary>编辑器测试：指定视线（不为空时用它，不用眼动 / 头）。</summary>
        public static Ray? SimGaze;
        /// <summary>编辑器测试：下一帧当作某只手（0 左、1 右）捏了一下。</summary>
        public static int SimClick = -1;

        // ---------------- 对外接口 ----------------

        /// <summary>报一个可以“看 + 捏”的面：中心 c，半宽向量 hx、半高向量 hy（世界坐标，长度 = 半宽 / 半高）。
        /// dwell：要先看着它这么多秒，捏合才算数（弹琴时的暂停钮用，防误触）。direct：捏合点离中心这么近时直接算捏住它（不看视线，近处直接捏）。
        /// 返回 1 = 现在正被看着（按上一帧算），0 = 没有。</summary>
        public static float Offer(object owner, int key, Vector3 c, Vector3 hx, Vector3 hy, float dwell = 0f, float direct = 0f)
        {
            var m = I;
            if (!m) return 0f;
            m.offers.Add(new Item { owner = owner, key = key, c = c, hx = hx, hy = hy, dwell = dwell, direct = direct });
            return m.Is(owner, key) ? 1f : 0f;
        }
        /// <summary>同上，用一个 Transform 的本地平面（本地 XY 面、正面朝 −Z 或 +Z 都行）+ 本地矩形。</summary>
        public static float Offer(object owner, int key, Transform frame, Rect local, float localZ = 0f, float dwell = 0f)
        {
            var c = frame.TransformPoint(new Vector3(local.center.x, local.center.y, localZ));
            var hx = frame.TransformVector(new Vector3(local.width * 0.5f, 0f, 0f));
            var hy = frame.TransformVector(new Vector3(0f, local.height * 0.5f, 0f));
            return Offer(owner, key, c, hx, hy, dwell);
        }

        /// <summary>这一帧有一只手对着（owner, key）捏了一下。</summary>
        public static bool Click(object owner, int key) => Click(owner, key, out _);
        public static bool Click(object owner, int key, out int hand)
        {
            hand = -1;
            var m = inst;
            if (!m || m.clickFrame != Time.frameCount || !ReferenceEquals(m.clickOwner, owner) || m.clickKey != key) return false;
            hand = m.clickHand;
            return true;
        }

        /// <summary>某只手（0 左、1 右）正捏着。</summary>
        public static bool Pinching(int hand) => inst && hand >= 0 && hand < 2 && inst.pinching[hand];
        /// <summary>某只手这一帧刚捏上（不管对着什么）。</summary>
        public static bool PinchDown(int hand) => inst && hand >= 0 && hand < 2 && inst.pinchDownFrame[hand] == Time.frameCount;
        /// <summary>捏合点（拇指尖和食指尖的中点）。</summary>
        public static Vector3 PinchPoint(int hand) => inst && hand >= 0 && hand < 2 ? inst.pinchPt[hand] : Vector3.zero;
        /// <summary>现在被看着的东西是不是属于 owner（任意 key）。</summary>
        public static bool LookingAt(object owner) => inst && inst.winOwner != null && ReferenceEquals(inst.winOwner, owner);

        /// <summary>调试：现在被看着的是谁（类型名 + key），没有就是空串。</summary>
        public static string Looked => inst && inst.winOwner != null ? inst.winOwner.GetType().Name + "#" + inst.winKey : "";

        /// <summary>视线（一帧只算一次）。</summary>
        public static Ray Gaze() => I ? I.GazeRay() : new Ray(Vector3.zero, Vector3.forward);

        // ---------------- 内部 ----------------

        bool Is(object owner, int key) => winOwner != null && ReferenceEquals(winOwner, owner) && winKey == key;

        void Awake() { if (inst && inst != this) { Destroy(this); return; } inst = this; }

        void Update()
        {
            if (!hands) hands = FindAnyObjectByType<HandTapInput>();
            if (!head && Camera.main) head = Camera.main.transform;
            for (int h = 0; h < 2; h++)
            {
                var j = hands ? (h == 0 ? hands.Left : hands.Right) : null;
                if (j == null) { pinching[h] = false; continue; }
                float d = Vector3.Distance(j.thumbTip, j.indexTip);
                bool was = pinching[h];
                pinchPt[h] = (j.thumbTip + j.indexTip) * 0.5f;
                pinching[h] = was ? d < PinchOff : d < PinchOn;
                if (pinching[h] && !was)
                {
                    if (PalmToHead(j)) { pinching[h] = false; continue; }      // 掌心朝自己 = 系统手势，不抢
                    pinchDownFrame[h] = Time.frameCount;
                    Resolve(h, pinchPt[h]);
                }
            }
            if (SimClick >= 0) { int h = SimClick; SimClick = -1; pinchDownFrame[h] = Time.frameCount; Resolve(h, new Vector3(9e3f, 9e3f, 9e3f)); }
        }

        bool PalmToHead(HandJoints j)
        {
            if (!head) return false;
            var n = HandPose.PalmNormal(j);
            var toHead = head.position - j.wrist;
            return toHead.sqrMagnitude > 1e-4f && Vector3.Dot(n.normalized, toHead.normalized) > 0.55f;
        }

        /// <summary>一只手刚捏上：先看捏合点有没有直接捏在某个“可直接捏”的东西上，没有就算给开始捏那一刻看着的东西。</summary>
        void Resolve(int hand, Vector3 p)
        {
            object o = null; int k = 0; float best = 9f;
            foreach (var it in last)
            {
                if (it.direct <= 0f) continue;
                float d = Vector3.Distance(p, it.c);
                if (d < it.direct && d < best) { best = d; o = it.owner; k = it.key; }
            }
            if (o == null && winOwner != null && Time.time - winSince >= DwellOf(winOwner, winKey)) { o = winOwner; k = winKey; }
            if (o == null && prevOwner != null && Time.time < prevUntil && prevLooked >= DwellOf(prevOwner, prevKey)) { o = prevOwner; k = prevKey; }
            if (o == null) return;
            clickOwner = o; clickKey = k; clickHand = hand; clickFrame = Time.frameCount;
        }

        float DwellOf(object owner, int key)
        {
            foreach (var it in last) if (ReferenceEquals(it.owner, owner) && it.key == key) return it.dwell;
            return 0f;
        }

        void LateUpdate()
        {
            var ray = GazeRay();
            object bo = null; int bk = 0; float bs = 9e9f;
            foreach (var it in offers)
            {
                if (!Score(ray, it, Is(it.owner, it.key), out float s)) continue;
                if (s < bs) { bs = s; bo = it.owner; bk = it.key; }
            }
            bool same = bo != null && Is(bo, bk);
            if (!same)
            {
                if (winOwner != null) { prevOwner = winOwner; prevKey = winKey; prevUntil = Time.time + LookBack; prevLooked = Time.time - winSince; }
                winOwner = bo; winKey = bk; winSince = Time.time;
            }
            last.Clear(); last.AddRange(offers); offers.Clear();
        }

        /// <summary>测试用：视线 ray 能不能选中这个面（current：它是不是已经被看着，有粘性）。</summary>
        public static bool Hit(Ray ray, Vector3 c, Vector3 hx, Vector3 hy, bool current, out float score) => Score(ray, new Item { c = c, hx = hx, hy = hy }, current, out score);

        /// <summary>视线和一个面：落在面里 = 0°；落在面外 = 离面边缘的视角。在容差内返回 true，分数越小越优先。</summary>
        static bool Score(Ray ray, Item it, bool current, out float score)
        {
            score = 9e9f;
            var n = Vector3.Cross(it.hx, it.hy);
            float denom = Vector3.Dot(ray.direction, n);
            if (Mathf.Abs(denom) < 1e-9f) return false;
            float t = Vector3.Dot(it.c - ray.origin, n) / denom;
            if (t < 0.08f || t > 8f) return false;
            var v = ray.origin + ray.direction * t - it.c;
            float hx2 = it.hx.sqrMagnitude, hy2 = it.hy.sqrMagnitude;
            if (hx2 < 1e-10f || hy2 < 1e-10f) return false;
            float u = Vector3.Dot(v, it.hx) / hx2, w = Vector3.Dot(v, it.hy) / hy2;
            float ex = Mathf.Max(0f, Mathf.Abs(u) - 1f) * Mathf.Sqrt(hx2), ey = Mathf.Max(0f, Mathf.Abs(w) - 1f) * Mathf.Sqrt(hy2);
            float ang = Mathf.Atan2(Mathf.Sqrt(ex * ex + ey * ey), t) * Mathf.Rad2Deg;
            if (ang > TolDeg + (current ? StickDeg : 0f)) return false;
            score = ang + 0.05f * Mathf.Min(2f, Mathf.Sqrt(u * u + w * w)) - (current ? 0.6f : 0f) + t * 0.01f;
            return true;
        }

        // ---------------- 视线 ----------------
        int gazeFrame = -1; Ray gazeRay; Vector3 gazeDir;
        Ray GazeRay()
        {
            if (SimGaze.HasValue) return SimGaze.Value;
            if (gazeFrame == Time.frameCount) return gazeRay;
            gazeFrame = Time.frameCount;
            if (!head && Camera.main) head = Camera.main.transform;
            var h = head ? head : transform;
            var target = new Ray(h.position, h.forward);
#if ENABLE_PICO_XR_SDK && UNITY_ANDROID && !UNITY_EDITOR
            if (ReadEye(h, out var e)) target = e;
#endif
            gazeDir = gazeDir == Vector3.zero ? target.direction : Vector3.Slerp(gazeDir, target.direction, 1f - Mathf.Exp(-Time.deltaTime / 0.04f)).normalized;
            gazeRay = new Ray(target.origin, gazeDir);
            return gazeRay;
        }

#if ENABLE_PICO_XR_SDK
        EyeTrackingData eye = new EyeTrackingData { eyeDatas = new PerEyeData[(int)PerEyeUsage.EyeCount] };
        bool eyeStarted; float eyeRetry, eyeBad;
        bool ReadEye(Transform h, out Ray ray)
        {
            ray = default;
            if (!eyeStarted)
            {
                eyeRetry -= Time.unscaledDeltaTime;
                if (eyeRetry > 0f) return false;
                eyeRetry = 2f;
                var start = new EyeTrackingStartInfo { needCalibration = 0, mode = EyeTrackingMode.PXR_ETM_BOTH };
                eyeStarted = PXR_MotionTracking.StartEyeTracking(ref start) == 0;
                if (!eyeStarted) return false;
            }
            var info = new EyeTrackingDataGetInfo { displayTime = 0, flags = EyeTrackingDataGetFlags.PXR_EYE_POSITION | EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION };
            if (PXR_MotionTracking.GetEyeTrackingData(ref info, ref eye) != 0 || eye.eyeDatas == null) { Bad(); return false; }
            var c = eye.eyeDatas[(int)PerEyeUsage.Combined];
            if (c.isPoseValid == 0) { Bad(); return false; }
            var origin = h.parent;
            var o = new Vector3(c.pose.position.x, c.pose.position.y, -c.pose.position.z);
            var q = new Quaternion(c.pose.orientation.x, c.pose.orientation.y, -c.pose.orientation.z, -c.pose.orientation.w);
            var dir = origin ? origin.TransformDirection(q * Vector3.forward) : q * Vector3.forward;
            ray = new Ray(origin ? origin.TransformPoint(o) : o, dir.normalized);
            eyeBad = 0f;
            return true;
        }
        void Bad() { if ((eyeBad += Time.unscaledDeltaTime) > 3f) { var stop = new EyeTrackingStopInfo(); PXR_MotionTracking.StopEyeTracking(ref stop); eyeStarted = false; eyeBad = 0f; } }
        void OnApplicationPause(bool p) { if (!p) { eyeStarted = false; eyeRetry = 0f; } }
#endif
    }
}
