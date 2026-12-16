using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace ProPreview.Editor
{
    // Pro Preview in the Inspector: 3D models + particle effects + UI.
    [CustomPreview(typeof(GameObject))]
    public class ProInspectorPreview : ObjectPreview
    {
        // Instances that were drawn recently; used for the "Max previews" setting.
        static readonly Dictionary<ProInspectorPreview, double> _lastDrawn = new Dictionary<ProInspectorPreview, double>();
        ProPreviewCore _core;

        public override void Initialize(Object[] targets)
        {
            base.Initialize(targets);
            _core = new ProPreviewCore();
            EditorApplication.update += OnUpdate;
        }

        public override void Cleanup()
        {
            EditorApplication.update -= OnUpdate;
            _lastDrawn.Remove(this);
            if (_core != null) { _core.Dispose(); _core = null; }
            base.Cleanup();
        }

        void OnUpdate()
        {
            if (_core != null && _core.Tick()) InternalEditorUtility.RepaintAllViews();
        }

        static bool OverLimit(ProInspectorPreview self)
        {
            double now = EditorApplication.timeSinceStartup;
            int others = 0;
            foreach (var kv in _lastDrawn)
                if (kv.Key != self && now - kv.Value < 1.0) others++;
            return others >= ProPreviewSettings.D.maxPreviews;
        }

        public override bool HasPreviewGUI()
        {
            var go = target as GameObject;
            if (go == null) return false;
            if (OverLimit(this)) return false; // over the limit: Unity's default preview
            return go.GetComponentInChildren<ParticleSystem>(true) != null
                || go.GetComponentInChildren<Renderer>(true) != null
                || go.GetComponentInChildren<CanvasRenderer>(true) != null
                || go.GetComponent<RectTransform>() != null;
        }

        public override GUIContent GetPreviewTitle() => new GUIContent("Pro Preview");

        public override void OnPreviewSettings() { if (_core != null) _core.Toolbar(); }

        public override void OnPreviewGUI(Rect r, GUIStyle background)
        {
            if (_core == null) return;
            _lastDrawn[this] = EditorApplication.timeSinceStartup;
            _core.SetTarget(target as GameObject);
            _core.Draw(r, background);
        }
    }
}
