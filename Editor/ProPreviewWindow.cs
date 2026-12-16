using UnityEditor;
using UnityEngine;

namespace ProPreview.Editor
{
    // Dockable window that always follows the current selection - no clicking needed.
    public class ProPreviewWindow : EditorWindow
    {
        ProPreviewCore _core;
        GameObject _target;

        [MenuItem("Tools/Pro Preview/Open Window")]
        static void Open() => GetWindow<ProPreviewWindow>("Pro Preview");

        void OnEnable()
        {
            _core = new ProPreviewCore();
            EditorApplication.update += OnUpdate;
            Selection.selectionChanged += OnSelection;
            OnSelection();
        }

        void OnDisable()
        {
            EditorApplication.update -= OnUpdate;
            Selection.selectionChanged -= OnSelection;
            if (_core != null) { _core.Dispose(); _core = null; }
        }

        void OnSelection()
        {
            _target = Selection.activeGameObject;
            if (_core != null && _target != null) _core.SetTarget(_target);
            Repaint();
        }

        void OnUpdate() { if (_core != null && _core.Tick()) Repaint(); }

        void OnGUI()
        {
            GUILayout.BeginHorizontal(EditorStyles.toolbar);
            GUILayout.Label(_target != null ? _target.name : "Select a prefab or model", EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            _core.Toolbar();
            GUILayout.EndHorizontal();

            Rect r = GUILayoutUtility.GetRect(10, 10, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (_target != null) _core.Draw(r, GUIStyle.none);
        }
    }
}
