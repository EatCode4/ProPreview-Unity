using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ProPreview.Editor
{
    // Makes the Inspector open "Pro Preview" by default every time the selection changes.
    // (You can still pick Unity's own preview from the dropdown; it stays until you select something else.)
    [InitializeOnLoad]
    static class ProPreviewAutoSelect
    {
        static FieldInfo _previews, _selected;
        static System.Type _iwType;
        static bool _warned;
        static double _next;
        static readonly Dictionary<int, object> _seen = new Dictionary<int, object>();

        static ProPreviewAutoSelect() { EditorApplication.update += Update; }

        static FieldInfo FindField(System.Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                var f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        static void Update()
        {
            if (EditorApplication.timeSinceStartup < _next) return;
            _next = EditorApplication.timeSinceStartup + 0.1;
            try
            {
                if (_iwType == null) _iwType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.InspectorWindow");
                if (_iwType == null) return;
                if (_previews == null)
                {
                    _previews = FindField(_iwType, "m_Previews");
                    _selected = FindField(_iwType, "m_SelectedPreview");
                    if ((_previews == null || _selected == null) && !_warned)
                    {
                        _warned = true;
                        Debug.LogWarning("[Pro Preview] Could not auto-select the preview in this Unity version. Use Tools > Pro Preview > Open Window instead.");
                    }
                }
                if (_previews == null || _selected == null) return;

                foreach (var w in Resources.FindObjectsOfTypeAll(_iwType))
                {
                    var list = _previews.GetValue(w) as IList;
                    if (list == null || list.Count == 0) continue;
                    int id = w.GetInstanceID();
                    if (_seen.TryGetValue(id, out var old) && ReferenceEquals(old, list)) continue;
                    _seen[id] = list;                         // a new list = the selection changed
                    foreach (var item in list)
                    {
                        if (item is ProInspectorPreview pro && pro.HasPreviewGUI())
                        {
                            _selected.SetValue(w, item);
                            ((EditorWindow)w).Repaint();
                            break;
                        }
                    }
                }
            }
            catch { }
        }
    }
}
