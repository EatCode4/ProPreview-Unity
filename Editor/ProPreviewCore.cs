// Pro Preview - shared renderer used by the Inspector preview and the Pro Preview window.
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace ProPreview.Editor
{
    public class ProPreviewCore
    {
        static readonly System.Type VfxType =
            System.Type.GetType("UnityEngine.VFX.VisualEffect, Unity.VisualEffectGraph.Runtime");

        PreviewRenderUtility _pru;
        GameObject _instance;          // what lives in the preview scene (root or UI host)
        GameObject _content;           // the instantiated prefab
        ParticleSystem[] _systems = new ParticleSystem[0];
        Component[] _vfx = new Component[0];
        GameObject _current;
        Mesh _gridMesh;
        Material _gridMat;
        Skybox _skyComp;
        Material _skyMat; string _skyPath;
        bool _isUI;
        RectTransform _canvasRect;

        public bool Playing = true, Loop = true, AutoOrbit = false;
        public float Speed = 1f;

        float _time, _duration = 5f;
        double _lastTick;
        Vector2 _orbit = new Vector2(20f, -25f);
        Vector3 _pan;
        float _zoom = 1f;
        Vector2 _lightRot = new Vector2(40f, 40f);
        Bounds _bounds;
        bool _hasBounds;
        int _verts, _tris;

        ProPreviewData S => ProPreviewSettings.D;
        bool HasFx => _systems.Length > 0 || _vfx.Length > 0;
        public bool HasContent => _instance != null;

        // ---------- target ----------
        public void SetTarget(GameObject src)
        {
            if (src == _current && _instance != null) return;
            Build(src);
        }

        void EnsurePru()
        {
            if (_pru != null) return;
            _pru = new PreviewRenderUtility();
            var cam = _pru.camera;
            cam.fieldOfView = 30f; cam.nearClipPlane = 0.01f; cam.farClipPlane = 2000f;
            cam.clearFlags = CameraClearFlags.SolidColor;
        }

        void Build(GameObject src)
        {
            DestroyInstance();
            _current = src;
            if (src == null) return;
            EnsurePru();

            _content = Object.Instantiate(src);
            _content.hideFlags = HideFlags.HideAndDontSave;
            _content.SetActive(true);

            _isUI = _content.GetComponentInChildren<Canvas>(true) != null || _content.GetComponent<RectTransform>() != null;
            _canvasRect = null;
            if (_isUI) _instance = BuildUIHost(_content);
            else
            {
                _instance = _content;
                _instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
            _pru.AddSingleGO(_instance);

            _systems = _content.GetComponentsInChildren<ParticleSystem>(true);
            _vfx = VfxType != null ? _content.GetComponentsInChildren(VfxType, true) : new Component[0];

            _duration = 1f;
            foreach (var ps in _systems)
            {
                var m = ps.main;
                float d = m.duration + m.startLifetime.constantMax;
                if (d > _duration) _duration = d;
            }
            if (_systems.Length == 0 && _vfx.Length > 0) _duration = 5f;
            _duration = Mathf.Min(_duration, 30f);

            _verts = _tris = 0;
            foreach (var mf in _content.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh != null) { _verts += mf.sharedMesh.vertexCount; _tris += (int)(mf.sharedMesh.GetIndexCount(0) / 3); }
            foreach (var sk in _content.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (sk.sharedMesh != null) { _verts += sk.sharedMesh.vertexCount; _tris += (int)(sk.sharedMesh.GetIndexCount(0) / 3); }

            _time = 0f; _hasBounds = false; _pan = Vector3.zero;
            if (S.camLocked) { _orbit = S.lockOrbit; _zoom = S.lockZoom; }
            else if (_isUI) { _orbit = Vector2.zero; _zoom = 1f; }
            Restart();
            EditorApplication.delayCall += InternalEditorUtility.RepaintAllViews;
        }

        // UI elements and canvases are shown on a world-space canvas sized like the Game view.
        GameObject BuildUIHost(GameObject content)
        {
            Vector2 size = Handles.GetMainGameViewSize();
            if (size.x < 10 || size.y < 10) size = new Vector2(1920, 1080);

            var existing = content.GetComponent<Canvas>();
            if (existing != null && existing.isRootCanvas)
            {
                existing.renderMode = RenderMode.WorldSpace;
                var rt = (RectTransform)existing.transform;
                rt.sizeDelta = size; rt.localScale = Vector3.one * 0.01f;
                rt.position = Vector3.zero; rt.rotation = Quaternion.identity;
                _canvasRect = rt;
                return content;
            }
            var host = new GameObject("ProPreview_UIHost", typeof(Canvas)) { hideFlags = HideFlags.HideAndDontSave };
            var c = host.GetComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            var hrt = (RectTransform)host.transform;
            hrt.sizeDelta = size; hrt.localScale = Vector3.one * 0.01f;
            content.transform.SetParent(hrt, false);
            _canvasRect = hrt;
            return host;
        }

        void DestroyInstance()
        {
            if (_instance != null) Object.DestroyImmediate(_instance);
            if (_content != null) Object.DestroyImmediate(_content);
            _instance = _content = null;
            _systems = new ParticleSystem[0];
            _vfx = new Component[0];
        }

        public void Dispose()
        {
            DestroyInstance();
            if (_pru != null) { _pru.Cleanup(); _pru = null; }
            if (_gridMesh != null) Object.DestroyImmediate(_gridMesh);
            if (_gridMat != null) Object.DestroyImmediate(_gridMat);
        }

        // ---------- simulation ----------
        void SimAll(float t, bool restart)
        {
            foreach (var ps in _systems)
            {
                if (ps == null) continue;
                var parent = ps.transform.parent;
                if (parent != null && parent.GetComponentInParent<ParticleSystem>(true) != null) continue;
                ps.Simulate(t, true, restart, true);
            }
        }

        void VfxCall(string method, params object[] args)
        {
            if (VfxType == null) return;
            try
            {
                foreach (var v in _vfx)
                {
                    if (v == null) continue;
                    var types = new System.Type[args.Length];
                    for (int i = 0; i < args.Length; i++) types[i] = args[i].GetType();
                    var m = VfxType.GetMethod(method, types);
                    if (m != null) m.Invoke(v, args);
                }
            }
            catch { }
        }

        void VfxPause(bool paused)
        {
            if (VfxType == null) return;
            try { var p = VfxType.GetProperty("pause"); foreach (var v in _vfx) if (v != null && p != null) p.SetValue(v, paused); } catch { }
        }

        public void Restart()
        {
            _time = 0f;
            SimAll(0f, true);
            VfxPause(false); VfxCall("Reinit"); VfxCall("Play");
            Playing = true;
            _lastTick = EditorApplication.timeSinceStartup;
        }

        public void TogglePlay()
        {
            Playing = !Playing;
            _lastTick = EditorApplication.timeSinceStartup;
            VfxPause(!Playing);
            if (Playing && _time >= _duration) Restart();
        }

        void Seek(float t)
        {
            _time = Mathf.Clamp(t, 0f, _duration);
            SimAll(_time, true);
        }

        public bool Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            float real = (float)(now - _lastTick);
            _lastTick = now;
            if (_instance == null) return false;
            if (AutoOrbit) _orbit.y += real * 25f;

            if (Playing && HasFx)
            {
                float dt = real * Speed;
                _time += dt;
                if (_time > _duration)
                {
                    if (Loop) { Restart(); return true; }
                    _time = _duration; Playing = false;
                }
                else
                {
                    SimAll(dt, false);
                    if (_vfx.Length > 0) VfxCall("Simulate", dt, 1u);
                }
            }
            return Playing || AutoOrbit;
        }

        public void ResetCamera()
        {
            if (S.camLocked) { _orbit = S.lockOrbit; _zoom = S.lockZoom; }
            else { _orbit = _isUI ? Vector2.zero : new Vector2(20f, -25f); _zoom = 1f; }
            _pan = Vector3.zero; _hasBounds = false;
        }

        // ---------- toolbar (call inside a horizontal GUILayout) ----------
        public void Toolbar()
        {
            if (HasFx)
            {
                if (GUILayout.Button(Playing ? "Pause" : "Play", EditorStyles.miniButton, GUILayout.Width(46))) TogglePlay();
                if (GUILayout.Button("Restart", EditorStyles.miniButton, GUILayout.Width(52))) Restart();
                Loop = GUILayout.Toggle(Loop, "Loop", EditorStyles.miniButton, GUILayout.Width(38));
                Speed = GUILayout.HorizontalSlider(Speed, 0.1f, 3f, GUILayout.Width(50));
                GUILayout.Label(Speed.ToString("0.0") + "x", EditorStyles.miniLabel, GUILayout.Width(26));
            }
            EditorGUI.BeginChangeCheck();
            S.lights = GUILayout.Toggle(S.lights, "Light", EditorStyles.miniButton, GUILayout.Width(38));
            S.grid = GUILayout.Toggle(S.grid, "Grid", EditorStyles.miniButton, GUILayout.Width(36));
            if (_isUI) S.showCanvas = GUILayout.Toggle(S.showCanvas, "Canvas", EditorStyles.miniButton, GUILayout.Width(48));
            bool lk = GUILayout.Toggle(S.camLocked, "Lock", EditorStyles.miniButton, GUILayout.Width(36));
            if (lk != S.camLocked) { S.camLocked = lk; if (lk) { S.lockOrbit = _orbit; S.lockZoom = _zoom; } }
            if (EditorGUI.EndChangeCheck()) { ProPreviewSettings.Save(); _hasBounds = false; }
            AutoOrbit = GUILayout.Toggle(AutoOrbit, "Orbit", EditorStyles.miniButton, GUILayout.Width(38));
            if (GUILayout.Button("Reset", EditorStyles.miniButton, GUILayout.Width(40))) ResetCamera();
            if (GUILayout.Button("Settings", EditorStyles.miniButton, GUILayout.Width(52)))
                PopupWindow.Show(GUILayoutUtility.GetLastRect(), new ProPreviewSettingsPopup());
        }

        // ---------- drawing ----------
        public void Draw(Rect r, GUIStyle background)
        {
            var e = Event.current;
            if (e.type == EventType.Layout) return;

            bool hasFx = _systems.Length > 0;
            Rect view = hasFx ? new Rect(r.x, r.y, r.width, r.height - 22) : r;
            Rect slider = new Rect(r.x + 4, r.yMax - 20, r.width - 8, 16);

            if (hasFx)
            {
                EditorGUI.BeginChangeCheck();
                float t = GUI.HorizontalSlider(slider, _time, 0f, _duration);
                if (EditorGUI.EndChangeCheck()) { Playing = false; VfxPause(true); Seek(t); }
            }

            int id = GUIUtility.GetControlID(FocusType.Keyboard);
            bool inside = view.Contains(e.mousePosition);

            switch (e.type)
            {
                case EventType.MouseDown:
                    if (inside) GUIUtility.keyboardControl = id;
                    break;
                case EventType.MouseDrag:
                    if (inside)
                    {
                        if (e.button == S.panButton) _pan += new Vector3(-e.delta.x, e.delta.y, 0f) * 0.004f * _zoom * Mathf.Max(CurrentRadius(), 0.5f);
                        else if (e.shift) { _lightRot.y += e.delta.x; _lightRot.x += e.delta.y; }
                        else
                        {
                            _orbit.y += e.delta.x * 0.5f;
                            _orbit.x = Mathf.Clamp(_orbit.x + e.delta.y * 0.5f, -89f, 89f);
                        }
                        e.Use();
                    }
                    break;
                case EventType.ScrollWheel:
                    if (inside)
                    {
                        float k = e.shift ? 0.12f : 0.05f;
                        _zoom = Mathf.Clamp(_zoom * (1f + e.delta.y * k), 0.05f, 8f);
                        e.Use();
                    }
                    break;
                case EventType.KeyDown:
                    if (inside || GUIUtility.keyboardControl == id)
                    {
                        if (e.keyCode == KeyCode.Space) { Restart(); e.Use(); }
                        else if (e.keyCode == KeyCode.F) { ResetCamera(); e.Use(); }
                    }
                    break;
            }

            if (e.type != EventType.Repaint || _instance == null) return;
            EnsurePru();
            UpdateBounds();

            Vector3 center = _hasBounds ? _bounds.center : Vector3.zero;
            float radius = CurrentRadius();
            var cam = _pru.camera;
            float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * _zoom;
            var rot = Quaternion.Euler(_orbit.x, _orbit.y, 0f);

            _pru.lights[0].enabled = S.lights; _pru.lights[1].enabled = S.lights;
            _pru.lights[0].color = S.lightColor; _pru.lights[1].color = S.lightColor;
            _pru.lights[0].intensity = S.lightIntensity; _pru.lights[1].intensity = S.lightIntensity * 0.67f;
            _pru.lights[0].transform.rotation = Quaternion.Euler(_lightRot.x, _lightRot.y, 0f);
            _pru.lights[1].transform.rotation = Quaternion.Euler(-_lightRot.x, _lightRot.y + 180f, 0f);
            _pru.ambientColor = S.lights ? new Color(0.3f, 0.3f, 0.3f, 1f) : Color.white * 0.8f;

            ApplyBackground(cam);
            _pru.BeginPreview(view, background);
            Vector3 focus = center + rot * _pan;
            cam.transform.position = focus + rot * new Vector3(0f, 0f, -dist);
            cam.transform.LookAt(focus);
            if (S.grid && !_isUI) DrawGrid(radius);
            cam.Render();
            Texture tex = _pru.EndPreview();
            GUI.DrawTexture(view, tex, ScaleMode.StretchToFill, false);

            string stats = "";
            if (_systems.Length > 0)
            {
                int alive = 0;
                foreach (var ps in _systems) if (ps != null) alive += ps.particleCount;
                stats = "Particles: " + alive + "  Systems: " + _systems.Length;
            }
            if (_vfx.Length > 0) stats += (stats.Length > 0 ? "  " : "") + "VFX: " + _vfx.Length;
            if (_verts > 0) stats += (stats.Length > 0 ? "\n" : "") + "Verts: " + _verts + "  Tris: " + _tris;
            if (stats.Length > 0)
                GUI.Label(new Rect(view.x + 6, view.y + 4, 300, 34), stats, EditorStyles.whiteMiniLabel);
        }

        float CurrentRadius() => _hasBounds ? Mathf.Max(_bounds.extents.magnitude, 0.5f) : 1f;

        void ApplyBackground(Camera cam)
        {
            cam.backgroundColor = S.background;
            if (S.useSkybox)
            {
                if (_skyMat == null || _skyPath != S.skyboxPath)
                {
                    _skyPath = S.skyboxPath;
                    _skyMat = string.IsNullOrEmpty(_skyPath) ? RenderSettings.skybox : AssetDatabase.LoadAssetAtPath<Material>(_skyPath);
                }
                if (_skyMat != null)
                {
                    if (_skyComp == null) _skyComp = cam.gameObject.GetComponent<Skybox>() ?? cam.gameObject.AddComponent<Skybox>();
                    _skyComp.material = _skyMat; _skyComp.enabled = true;
                    cam.clearFlags = CameraClearFlags.Skybox;
                    return;
                }
            }
            if (_skyComp != null) _skyComp.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
        }

        void UpdateBounds()
        {
            if (_isUI)
            {
                var rt = (S.showCanvas && _canvasRect != null) ? _canvasRect : _content.GetComponent<RectTransform>();
                if (rt == null) return;
                var c = new Vector3[4];
                rt.GetWorldCorners(c);
                _bounds = new Bounds(c[0], Vector3.zero);
                for (int i = 1; i < 4; i++) _bounds.Encapsulate(c[i]);
                _hasBounds = true;
                return;
            }
            foreach (var rend in _instance.GetComponentsInChildren<Renderer>())
            {
                if (!rend.enabled) continue;
                var b = rend.bounds;
                if (b.size.sqrMagnitude < 1e-6f) continue;
                if (!_hasBounds) { _bounds = b; _hasBounds = true; }
                else _bounds.Encapsulate(b);
            }
            if (_hasBounds && _bounds.extents.magnitude > 50f)
                _bounds.extents = _bounds.extents.normalized * 50f;
        }

        void DrawGrid(float radius)
        {
            if (_gridMat == null)
            {
                var sh = Shader.Find("Hidden/Internal-Colored");
                if (sh == null) return;
                _gridMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                _gridMat.SetInt("_ZWrite", 0);
            }
            if (_gridMesh == null)
            {
                _gridMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                const int n = 10;
                var v = new System.Collections.Generic.List<Vector3>();
                var c = new System.Collections.Generic.List<Color>();
                var idx = new System.Collections.Generic.List<int>();
                for (int i = -n; i <= n; i++)
                {
                    var col = new Color(1, 1, 1, i == 0 ? 0.35f : 0.12f);
                    int b = v.Count;
                    v.Add(new Vector3(i, 0, -n)); v.Add(new Vector3(i, 0, n));
                    v.Add(new Vector3(-n, 0, i)); v.Add(new Vector3(n, 0, i));
                    for (int k = 0; k < 4; k++) c.Add(col);
                    idx.Add(b); idx.Add(b + 1); idx.Add(b + 2); idx.Add(b + 3);
                }
                _gridMesh.SetVertices(v); _gridMesh.SetColors(c);
                _gridMesh.SetIndices(idx, MeshTopology.Lines, 0);
            }
            float s = Mathf.Max(radius * 0.25f, 0.1f);
            // Ground: lowest point of the real meshes (ignores particle/trail bounds). No meshes = prefab origin.
            float y = 0f; bool anyMesh = false; float minY = float.MaxValue;
            foreach (var rend in _instance.GetComponentsInChildren<Renderer>())
            {
                if (!rend.enabled || !(rend is MeshRenderer || rend is SkinnedMeshRenderer)) continue;
                if (rend.bounds.size.sqrMagnitude < 1e-6f) continue;
                anyMesh = true; if (rend.bounds.min.y < minY) minY = rend.bounds.min.y;
            }
            if (anyMesh) y = minY;
            _pru.DrawMesh(_gridMesh, Matrix4x4.TRS(new Vector3(0, y, 0), Quaternion.identity, Vector3.one * s), _gridMat, 0);
        }

        // Best effort: make the Inspector pick our preview instead of Unity's default one.
        public static void SelectInInspector(object preview)
        {
            try
            {
                var iw = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.InspectorWindow");
                if (iw == null) return;
                foreach (var w in Resources.FindObjectsOfTypeAll(iw))
                {
                    for (var t = w.GetType(); t != null; t = t.BaseType)
                        foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
                            if (f.Name == "m_SelectedPreview" && f.FieldType.IsInstanceOfType(preview))
                                f.SetValue(w, preview);
                    ((EditorWindow)w).Repaint();
                }
            }
            catch { }
        }
    }
}
