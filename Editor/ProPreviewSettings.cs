using UnityEditor;
using UnityEngine;

namespace ProPreview.Editor
{
    [System.Serializable]
    public class ProPreviewData
    {
        public Color background = new Color(0.12f, 0.12f, 0.14f, 1f);
        public Color lightColor = Color.white;
        public float lightIntensity = 1.2f;
        public int panButton = 2;            // 0 left, 1 right, 2 middle
        public bool useSkybox = false;
        public string skyboxPath = "";       // custom skybox material asset path ("" = scene default)
        public int maxPreviews = 2;          // max simultaneous Inspector previews
        public bool lights = true;
        public bool grid = true;
        public bool showCanvas = true;       // UI: frame the whole canvas
        public bool camLocked = false;
        public Vector2 lockOrbit = new Vector2(20f, -25f);
        public float lockZoom = 1f;
    }

    public static class ProPreviewSettings
    {
        const string Key = "ProPreview.Settings.v1";
        static ProPreviewData _d;

        public static ProPreviewData D
        {
            get
            {
                if (_d == null)
                {
                    _d = new ProPreviewData();
                    var json = EditorPrefs.GetString(Key, "");
                    if (!string.IsNullOrEmpty(json)) { try { JsonUtility.FromJsonOverwrite(json, _d); } catch { } }
                }
                return _d;
            }
        }

        public static void Save() => EditorPrefs.SetString(Key, JsonUtility.ToJson(D));
    }

    public class ProPreviewSettingsPopup : PopupWindowContent
    {
        static readonly string[] PanNames = { "Left mouse", "Right mouse", "Middle mouse" };

        public override Vector2 GetWindowSize() => new Vector2(280, 190);

        public override void OnGUI(Rect rect)
        {
            var d = ProPreviewSettings.D;
            EditorGUI.BeginChangeCheck();
            GUILayout.Label("Pro Preview Settings", EditorStyles.boldLabel);
            d.background = EditorGUILayout.ColorField("Background", d.background);
            d.lightColor = EditorGUILayout.ColorField("Light color", d.lightColor);
            d.lightIntensity = EditorGUILayout.Slider("Light intensity", d.lightIntensity, 0f, 3f);
            d.panButton = EditorGUILayout.Popup("Pan button", d.panButton, PanNames);
            d.useSkybox = EditorGUILayout.Toggle("Use skybox", d.useSkybox);
            using (new EditorGUI.DisabledScope(!d.useSkybox))
            {
                var mat = string.IsNullOrEmpty(d.skyboxPath) ? null : AssetDatabase.LoadAssetAtPath<Material>(d.skyboxPath);
                var nm = (Material)EditorGUILayout.ObjectField("Skybox material", mat, typeof(Material), false);
                d.skyboxPath = nm != null ? AssetDatabase.GetAssetPath(nm) : "";
            }
            d.maxPreviews = EditorGUILayout.IntSlider("Max previews", d.maxPreviews, 1, 8);
            if (EditorGUI.EndChangeCheck()) { ProPreviewSettings.Save(); editorWindow.Repaint(); }
        }
    }
}
