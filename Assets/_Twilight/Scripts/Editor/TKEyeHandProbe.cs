using System.Reflection;
using UnityEngine;

namespace Twilight.EditorTools
{
    /// <summary>第四十二轮：运行模式里模拟“看 + 捏”（编辑器没有眼动和手），一步一步从命令行调，验证各界面的眼手交互。</summary>
    public static class TKEyeHandProbe
    {
        static TKMusicBox Box => Object.FindAnyObjectByType<TKMusicBox>();
        static Vector3 Eye => Camera.main ? Camera.main.transform.position : Vector3.zero;
        static readonly BindingFlags F = BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>看向世界里的一点；offDeg：再往右偏多少度（负数往左）。</summary>
        public static string Aim(Vector3 p, float offDeg = 0f)
        {
            var d = (p - Eye).normalized;
            if (offDeg != 0f) d = Quaternion.AngleAxis(offDeg, Vector3.up) * d;
            TKEyeHand.SimGaze = new Ray(Eye, d);
            return $"看向 {p} 偏 {offDeg:F1}°";
        }
        public static void Clear() => TKEyeHand.SimGaze = null;

        /// <summary>八音盒第 i 颗钮（0 ◀、1 ▶、2 开始、3 齿轮、4 退出）的中心；edge：改看它右边缘。</summary>
        public static Vector3 Button(int i, bool edge = false)
        {
            var b = Box;
            var t = new[] { b.btnPrev, b.btnNext, b.btnStart, b.btnSettings, b.btnExit }[i];
            var rest = ((Vector3[])typeof(TKMusicBox).GetField("btnRest", F).GetValue(b))[i];
            var c = t.parent.TransformPoint(rest);
            if (!edge) return c;
            var half = ((Vector2[])typeof(TKMusicBox).GetField("btnHalf", F).GetValue(b))[i];
            float scale = b.scale;
            return c + b.body.right * half.x * scale;
        }
        public static string AimButton(int i, float offDeg = 0f, bool edge = false) => Aim(Button(i, edge), offDeg);
        public static string AimPlaque() => Aim(Box.PlaqueTransform.position);

        public static void Click(int hand = 1) => TKEyeHand.SimClick = hand;

        public static string Status()
        {
            var b = Box;
            bool conf = b && (bool)typeof(TKMusicBox).GetProperty("ExitConfirming", F).GetValue(b);
            var pause = Object.FindAnyObjectByType<TKPauseButton>();
            var ses = Object.FindAnyObjectByType<TKSession>();
            var g = Object.FindAnyObjectByType<GameDirector>();
            return $"看着[{TKEyeHand.Looked}] 歌#{(b ? b.songIndex : -1)} {(b ? b.SongId : "")} 面板{(b && b.PanelOpen)} 设置{(b && b.InSettings)} 确认退出{conf} 盒子显示{(b && b.Visible)} 状态{(ses ? ses.StateName : "")} 游戏{(g && g.Game != null ? g.Game.State.ToString() : "无")} 暂停钮{(pause ? pause.Shown : false)}";
        }

        /// <summary>曲目面板第 i 个格子（TKSongPanel targets）中心的世界坐标。</summary>
        public static Vector3 PanelTarget(int i)
        {
            var p = Object.FindAnyObjectByType<TKSongPanel>();
            var list = (System.Collections.IList)typeof(TKSongPanel).GetField("targets", F).GetValue(p);
            var r = (Rect)list[i].GetType().GetField("r").GetValue(list[i]);
            return p.transform.TransformPoint(new Vector3(r.center.x, r.center.y, 0f));
        }
        public static string AimPanel(int i) => Aim(PanelTarget(i));

        /// <summary>模拟一只手的关节（捏着 / 没捏），放在 at。</summary>
        public static string Hand(int hand, Vector3 at, bool pinch)
        {
            var hi = Object.FindAnyObjectByType<HandTapInput>();
            float m = hand == 0 ? -1f : 1f;                                 // 左手左右镜像（否则掌心朝上，会被当成系统手势）
            Vector3 V(float x, float y, float z) => new(x * m, y, z);
            var j = new HandJoints
            {
                right = hand == 1, wrist = at + V(0f, -0.02f, -0.08f),
                indexTip = at + V(0.004f, 0f, 0f), thumbTip = at + V(pinch ? -0.004f : -0.05f, 0f, 0f),
                middleTip = at + V(0.01f, -0.03f, 0.02f), ringTip = at + V(0.015f, -0.035f, 0.015f), pinkyTip = at + V(0.02f, -0.04f, 0.01f),
                indexProx = at + V(0f, -0.01f, -0.05f), middleProx = at + V(0.01f, -0.015f, -0.05f), ringProx = at + V(0.02f, -0.015f, -0.05f), pinkyProx = at + V(0.03f, -0.015f, -0.05f),
            };
            if (hand == 0) hi.simLeft = j; else hi.simRight = j;
            return $"手{hand} @ {at} 捏{pinch}";
        }
        public static void NoHands() { var hi = Object.FindAnyObjectByType<HandTapInput>(); hi.simLeft = null; hi.simRight = null; }

        public static Vector3 Knob(int k) => Object.FindAnyObjectByType<TKGrabHandles>().Pos(k);
        public static string Rig() { var r = GameObject.Find("StageRig"); return r ? $"琴台 {r.transform.position.ToString("F3")} 转 {r.transform.eulerAngles.y:F1}" : "无琴台"; }
    }
}
