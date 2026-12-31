using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Fishy
{
    /// <summary>
    /// Plays a fisher's animation clips (made in Blender, imported from FBX) with smooth crossfades.
    /// Two layers: the whole body (idle, walk, run, dodge, death) and an upper-body layer on top
    /// (rod, cast, reel, attacks, block, eat). Game code picks a clip and a time every frame;
    /// the animator blends between clips so changes never pop.
    /// </summary>
    [DefaultExecutionOrder(1000)]   // after every script that asks for clips this frame
    public class FisherAnimator : MonoBehaviour
    {
        /// <summary>Who wins the upper body when several scripts ask in the same frame.</summary>
        public const int PriorityAction = 1, PriorityEat = 2, PriorityHit = 3;

        /// <summary>Runs right after the pose is evaluated each frame (e.g. to draw the fishing line from the rod tip).</summary>
        public System.Action AfterEvaluate;

        int reqClip = -1, reqPriority = -1;
        float reqTime;
        bool reqLoop;
        public float FadeTime = 0.14f;

        PlayableGraph graph;
        AnimationMixerPlayable baseMixer, upperMixer;
        AnimationLayerMixerPlayable layers;
        readonly Dictionary<string, int> index = new Dictionary<string, int>();
        readonly List<AnimationClipPlayable> baseClips = new List<AnimationClipPlayable>();
        readonly List<AnimationClipPlayable> upperClips = new List<AnimationClipPlayable>();
        readonly List<float> lengths = new List<float>();
        readonly List<string> clipNames = new List<string>();
        float[] baseW, upperW;
        int baseCur = -1, upperCur = -1;
        float upperLayerW;
        bool upperWanted;

        public bool Ready { get; private set; }

        public void Init(Animator animator, AnimationClip[] clips, Transform chest)
        {
            graph = PlayableGraph.Create("Fisher " + name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);   // evaluated at the end of LateUpdate
            var output = AnimationPlayableOutput.Create(graph, "Anim", animator);

            int n = clips.Length;
            baseMixer = AnimationMixerPlayable.Create(graph, n);
            upperMixer = AnimationMixerPlayable.Create(graph, n);
            for (int i = 0; i < n; i++)
            {
                string key = Short(clips[i].name);
                index[key] = i;
                clipNames.Add(key);
                lengths.Add(Mathf.Max(0.01f, clips[i].length));
                var a = AnimationClipPlayable.Create(graph, clips[i]);
                a.SetApplyFootIK(false);
                a.SetSpeed(0);                // time is set by hand every frame
                graph.Connect(a, 0, baseMixer, i);
                baseClips.Add(a);
                var b = AnimationClipPlayable.Create(graph, clips[i]);
                b.SetApplyFootIK(false);
                b.SetSpeed(0);
                graph.Connect(b, 0, upperMixer, i);
                upperClips.Add(b);
            }
            baseW = new float[n];
            upperW = new float[n];

            layers = AnimationLayerMixerPlayable.Create(graph, 2);
            graph.Connect(baseMixer, 0, layers, 0);
            graph.Connect(upperMixer, 0, layers, 1);
            layers.SetInputWeight(0, 1f);
            layers.SetInputWeight(1, 0f);
            if (chest != null) layers.SetLayerMaskFromAvatarMask(1, UpperBodyMask(animator.transform, chest));
            output.SetSourcePlayable(layers);
            graph.Play();
            Ready = true;
            // Start in Idle so the first frame isn't the bind pose.
            if (index.TryGetValue("Idle", out int idle))
            {
                baseCur = idle;
                baseW[idle] = 1f;
                baseMixer.SetInputWeight(idle, 1f);
                graph.Evaluate(0f);
            }
        }

        /// <summary>"Armature|Walk" or "Fisher_Harpooner|Walk" becomes "Walk".</summary>
        static string Short(string clipName)
        {
            int bar = clipName.LastIndexOf('|');
            return bar >= 0 ? clipName.Substring(bar + 1) : clipName;
        }

        static AvatarMask UpperBodyMask(Transform root, Transform chest)
        {
            var mask = new AvatarMask();
            var all = root.GetComponentsInChildren<Transform>(true);
            mask.transformCount = all.Length;
            for (int i = 0; i < all.Length; i++)
            {
                mask.SetTransformPath(i, AnimationUtility_CalculatePath(all[i], root));
                mask.SetTransformActive(i, all[i] == chest || all[i].IsChildOf(chest));
            }
            return mask;
        }

        static string AnimationUtility_CalculatePath(Transform t, Transform root)
        {
            if (t == root) return "";
            string path = t.name;
            for (var p = t.parent; p != null && p != root; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        public bool Has(string clip) => index.ContainsKey(clip);
        public float Length(string clip) => index.TryGetValue(clip, out int i) ? lengths[i] : 1f;

        /// <summary>Whole-body clip at a normalized time (0..1; wraps for loops).</summary>
        // What was last asked for, so co-op can send it to friends.
        public string NetBase { get; private set; }
        public float NetBaseTime { get; private set; }
        public string NetUpper { get; private set; }
        public float NetUpperTime { get; private set; }

        public void Base(string clip, float normalizedTime, bool loop = true)
        {
            if (!Ready || !index.TryGetValue(clip, out int i)) return;
            NetBase = clip;
            NetBaseTime = loop ? normalizedTime - Mathf.Floor(normalizedTime) : Mathf.Clamp01(normalizedTime);
            baseCur = i;
            SetTime(baseClips[i], i, normalizedTime, loop);
        }

        /// <summary>
        /// Ask for an upper-body clip this frame. The highest priority request wins; with no request
        /// the upper body fades back to the base animation. Passing null asks for nothing.
        /// </summary>
        public void Upper(string clip, float normalizedTime = 0f, bool loop = true, int priority = PriorityAction)
        {
            if (!Ready || clip == null || !index.TryGetValue(clip, out int i)) return;
            if (priority < reqPriority) return;
            reqPriority = priority;
            reqClip = i;
            reqTime = normalizedTime;
            reqLoop = loop;
        }

        void SetTime(AnimationClipPlayable p, int i, float nt, bool loop)
        {
            nt = loop ? nt - Mathf.Floor(nt) : Mathf.Clamp01(nt);
            p.SetTime(nt * lengths[i]);
        }

        void LateUpdate()
        {
            if (!Ready) return;
            upperWanted = reqClip >= 0;
            NetUpper = upperWanted ? clipNames[reqClip] : null;
            NetUpperTime = upperWanted ? (reqLoop ? reqTime - Mathf.Floor(reqTime) : Mathf.Clamp01(reqTime)) : 0f;
            if (upperWanted)
            {
                upperCur = reqClip;
                SetTime(upperClips[reqClip], reqClip, reqTime, reqLoop);
            }
            reqClip = -1;
            reqPriority = -1;

            float k = FadeTime <= 0f ? 1f : Mathf.Clamp01(Time.deltaTime / FadeTime);
            Blend(baseMixer, baseW, baseCur, k);
            Blend(upperMixer, upperW, upperCur, k);
            upperLayerW = Mathf.MoveTowards(upperLayerW, upperWanted ? 1f : 0f, k);
            layers.SetInputWeight(1, upperLayerW);
            graph.Evaluate(Time.deltaTime);
            AfterEvaluate?.Invoke();
        }

        static void Blend(AnimationMixerPlayable mixer, float[] w, int cur, float k)
        {
            float total = 0f;
            for (int i = 0; i < w.Length; i++)
            {
                w[i] = Mathf.MoveTowards(w[i], i == cur ? 1f : 0f, k);
                total += w[i];
            }
            if (total <= 0f && cur >= 0) { w[cur] = 1f; total = 1f; }
            for (int i = 0; i < w.Length; i++) mixer.SetInputWeight(i, total > 0f ? w[i] / total : 0f);
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }

    /// <summary>
    /// Loads a modelled fisher from Resources/Fishers/Fisher_[Kind] (an FBX made in Blender),
    /// swaps its materials for the toon shader and finds the bones the game needs.
    /// Returns null if the model isn't in the project, and the game uses the shape-built fisher.
    /// </summary>
    public static class FisherModel
    {
        /// <summary>Blender units are metres; this makes the fishers fit the 1.6 m collision capsule.</summary>
        public const float ModelScale = 0.76f;   // the models are about 2.1 m tall in Blender: about 1.6 m in the game
        static readonly Regex HexColour = new Regex("[0-9A-Fa-f]{6}");

        public static GameObject Load(FisherKind kind) => Resources.Load<GameObject>("Fishers/Fisher_" + kind);

        public static AnimationClip[] Clips(FisherKind kind)
        {
            var all = Resources.LoadAll<AnimationClip>("Fishers/Fisher_" + kind);
            var list = new List<AnimationClip>();
            foreach (var c in all)
                if (!c.name.StartsWith("__preview__")) list.Add(c);
            return list.ToArray();
        }

        public static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        /// <summary>Material names carry their colour ("C_FFD84A"); use the toon material for it.</summary>
        public static void ApplyToon(GameObject model)
        {
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    var m = HexColour.Match(mats[i].name);
                    Color c = m.Success ? Toon.Hex(m.Value) : mats[i].color;
                    mats[i] = Toon.Mat(c);
                }
                r.sharedMaterials = mats;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
        }

        /// <summary>
        /// Makes the attachment point for rods and weapons: its +Y runs along the grip bones
        /// (Grip.R to GripTip.R) and its +Z toward GripUp.R. Call while the model is in its bind pose.
        /// </summary>
        public static Transform MakeGrip(Transform model)
        {
            var grip = Find(model, "Grip.R");
            var tip = Find(model, "GripTip.R");
            var up = Find(model, "GripUp.R");
            var hand = grip != null ? grip : Find(model, "Hand.R");
            if (hand == null) return null;
            var attach = new GameObject("Attach").transform;
            attach.SetParent(hand, false);
            attach.position = hand.position;
            if (grip != null && tip != null)
            {
                Vector3 along = (tip.position - grip.position).normalized;
                Vector3 fwd = up != null ? (up.position - grip.position) : model.forward;
                fwd = Vector3.ProjectOnPlane(fwd, along).normalized;
                attach.rotation = Quaternion.LookRotation(fwd, along);
            }
            else attach.rotation = Quaternion.LookRotation(model.forward, Vector3.up);
            // Props are modelled in the old character's size; scale them to match the model.
            attach.localScale = Vector3.one * (1f / Mathf.Max(0.01f, attach.lossyScale.x)) * 1f;
            return attach;
        }
    }
}
