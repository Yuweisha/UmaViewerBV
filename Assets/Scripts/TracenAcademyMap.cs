using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// Loads the locally authored Tracen Academy map (converted from Tracen Academy.blend).
/// Geometry lives in Resources/TracenAcademy/Prefabs (21 area prefabs built from the
/// exported FBX with the Tracen/Procedural URP shader materials), lights in
/// Resources/TracenAcademy/lights (exported from Blender, 1155 entries).
/// </summary>
public static class TracenAcademyMap
{
    public const string PrefabFolder = "TracenAcademy/Prefabs";
    public const string LightsResource = "TracenAcademy/lights";
    public const float GroundY = 0.05f;
    public const int ActiveLightBudget = 4;

    private static readonly Vector3 DefaultSpawn = new Vector3(-0.74f, GroundY, -62.7f);
    private static Vector3 _spawn = DefaultSpawn;
    private static bool _hasSpawn;
    public static bool HasCustomSun { get; private set; }
    public static int LastLightCount { get; private set; }
    public static int LastPrefabCount { get; private set; }
    public static int LastColliderCount { get; private set; }
    public static readonly System.Collections.Generic.List<MeshCollider> Colliders = new System.Collections.Generic.List<MeshCollider>(16000);
    private static Light _sun;
    private static AssetBundle _bundle;
    private static AssetBundle _sharedBundle;
    private static readonly List<AssetBundle> _regionBundles = new List<AssetBundle>();
    private static bool _bundleTried;
    private static Material _skyMat;
    private static TextAsset _lightsAsset;

    /// <summary>
    /// Optional external distribution:
    ///  - single bundle: tracenacademy.unity3d next to the exe or in StreamingAssets
    ///  - split bundle set: folder "tracenacademy_parts" (tracen_shared.unity3d + tracen_*.unity3d)
    /// </summary>
    private static void TryOpenBundle()
    {
        if (_bundleTried) return;
        _bundleTried = true;
        try
        {
            string exeDir = Path.GetDirectoryName(Application.dataPath);
            string s1 = Path.Combine(Application.streamingAssetsPath, "tracenacademy.unity3d");
            string s2 = Path.Combine(exeDir, "tracenacademy.unity3d");
            string path = File.Exists(s1) ? s1 : (File.Exists(s2) ? s2 : null);
            if (path != null)
            {
                _bundle = AssetBundle.LoadFromFile(path);
                if (_bundle == null)
                {
                    Debug.LogWarning("[TracenMap] external bundle load failed: " + path);
                    return;
                }
                _lightsAsset = LoadBundleAsset<TextAsset>(_bundle, "lights.json");
                _skyMat = LoadBundleAsset<Material>(_bundle, "/sky.mat");
                Debug.LogWarning("[TracenMap] external bundle used: " + path + " assets=" + _bundle.GetAllAssetNames().Length);
                return;
            }
            // split set
            string[] dirs =
            {
                Path.Combine(Application.streamingAssetsPath, "tracenacademy_parts"),
                Path.Combine(exeDir, "tracenacademy_parts"),
                Path.Combine(Application.persistentDataPath, "tracenacademy_parts")
            };
            foreach (var dir in dirs)
            {
                if (!Directory.Exists(dir)) continue;
                string sharedPath = Path.Combine(dir, "tracen_shared.unity3d");
                if (!File.Exists(sharedPath)) continue;
                _sharedBundle = AssetBundle.LoadFromFile(sharedPath);
                if (_sharedBundle == null) continue;
                _lightsAsset = LoadBundleAsset<TextAsset>(_sharedBundle, "lights.json");
                _skyMat = LoadBundleAsset<Material>(_sharedBundle, "/sky.mat");
                foreach (var f in Directory.GetFiles(dir, "tracen_*.unity3d"))
                {
                    if (string.Equals(Path.GetFileName(f), "tracen_shared.unity3d", StringComparison.OrdinalIgnoreCase)) continue;
                    var rb = AssetBundle.LoadFromFile(f);
                    if (rb != null) _regionBundles.Add(rb);
                }
                Debug.LogWarning("[TracenMap] external parts used: " + dir + " regionBundles=" + _regionBundles.Count + " sharedAssets=" + _sharedBundle.GetAllAssetNames().Length);
                return;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TracenMap] external bundle error: " + e.Message);
        }
    }

    private static T LoadBundleAsset<T>(AssetBundle ab, string suffix) where T : UnityEngine.Object
    {
        var names = ab.GetAllAssetNames();
        string lowSuffix = suffix.ToLowerInvariant();
        for (int i = 0; i < names.Length; i++)
        {
            if (names[i].ToLowerInvariant().EndsWith(lowSuffix))
            {
                return ab.LoadAsset<T>(names[i]);
            }
        }
        return null;
    }

    private static GameObject[] LoadPrefabs()
    {
        TryOpenBundle();
        if (_regionBundles.Count > 0)
        {
            var list = new List<GameObject>(32);
            foreach (var rb in _regionBundles)
            {
                var names = rb.GetAllAssetNames();
                for (int i = 0; i < names.Length; i++)
                {
                    string low = names[i].ToLowerInvariant();
                    if (low.EndsWith(".prefab") && low.IndexOf("/prefabs/", StringComparison.Ordinal) >= 0)
                    {
                        var g = rb.LoadAsset<GameObject>(names[i]);
                        if (g != null) list.Add(g);
                    }
                }
            }
            if (list.Count > 0) return list.ToArray();
        }
        if (_bundle != null)
        {
            var names = _bundle.GetAllAssetNames();
            var list = new List<GameObject>(32);
            for (int i = 0; i < names.Length; i++)
            {
                string n = names[i];
                string low = n.ToLowerInvariant();
                if (low.EndsWith(".prefab") && low.IndexOf("/prefabs/", StringComparison.Ordinal) >= 0)
                {
                    var g = _bundle.LoadAsset<GameObject>(n);
                    if (g != null) list.Add(g);
                }
            }
            if (list.Count > 0) return list.ToArray();
        }
        return Resources.LoadAll<GameObject>(PrefabFolder);
    }

    /// <summary>Re-scan bundle locations (call after an on-demand download placed new files).</summary>
    public static void ResetBundleState()
    {
        _bundleTried = false;
        if (_bundle != null) { try { _bundle.Unload(false); } catch { } _bundle = null; }
        if (_sharedBundle != null) { try { _sharedBundle.Unload(false); } catch { } _sharedBundle = null; }
        for (int i = 0; i < _regionBundles.Count; i++)
        {
            try { if (_regionBundles[i] != null) _regionBundles[i].Unload(false); } catch { }
        }
        _regionBundles.Clear();
        _lightsAsset = null;
        _skyMat = null;
    }

    /// <summary>True when the map can be built without downloading: local bundle/parts or embedded Resources.</summary>
    public static bool HasLocalSource()
    {
        TryOpenBundle();
        if (_regionBundles.Count > 0 || _bundle != null) return true;
        return Resources.Load<GameObject>(PrefabFolder + "/01_meadow") != null;
    }

    public static Vector3 GetSpawn(Transform root)
    {
        return _hasSpawn ? _spawn : root.position + Vector3.up * 0.1f;
    }

    public static void ResetState()
    {
        HasCustomSun = false;
        _hasSpawn = false;
        _sun = null;
        _spawn = DefaultSpawn;
    }

    /// <summary>Called after the exploration scene becomes active (RenderSettings are per-scene).</summary>
    public static void ApplyEnvironment(Camera cam)
    {
        if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
        var sky = _skyMat != null ? _skyMat : Resources.Load<Material>("TracenAcademy/Sky");
        if (sky != null) RenderSettings.skybox = sky;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.56f, 0.64f, 0.78f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.42f, 0.46f, 0.50f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.20f, 0.22f, 0.19f, 1f);
        RenderSettings.fog = false;
        if (_sun != null) RenderSettings.sun = _sun;
        Debug.LogWarning("[TracenMap] env sky=" + (sky != null) + " sun=" + (_sun != null) + " cam=" + (cam != null));
    }

    public static GameObject Build(Transform parent)
    {
        var prefabs = LoadPrefabs();
        if (prefabs == null || prefabs.Length == 0)
        {
            Debug.LogWarning("[TracenMap] 资源缺失 Resources/" + PrefabFolder);
            return null;
        }

        var root = new GameObject("TracenAcademyMap");
        root.transform.SetParent(parent, false);
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;

        var geo = new GameObject("Geometry");
        geo.transform.SetParent(root.transform, false);
        int built = 0;
        foreach (var pf in prefabs)
        {
            if (pf == null) continue;
            var inst = UnityEngine.Object.Instantiate(pf, root.transform);
            inst.name = pf.name;
            // do NOT touch prefab-root rotation: FBX axis conversion (-90 X) lives there
            built++;
        }
        LastPrefabCount = built;

        BuildLights(root.transform);
        BuildGround(root.transform);
        BuildColliders(root.transform);

        _hasSpawn = true;
        Debug.LogWarning("[TracenMap] built prefabs=" + built + " lights=" + LastLightCount + " spawn=" + _spawn.ToString("F1"));
        return root;
    }

    private static void BuildGround(Transform parent)
    {
        // Invisible flat ground named "turf_ground" so RaceExplorerActorController.InstallGround
        // (mesh name starts with turf/dirt/base_lm) has a standing surface.
        float x0 = -1220f, x1 = 1220f, z0 = -1360f, z1 = 1140f;
        var go = new GameObject("turf_ground");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3((x0 + x1) * 0.5f, GroundY, (z0 + z1) * 0.5f);
        var m = new Mesh { name = "turf_ground" };
        float hx = (x1 - x0) * 0.5f, hz = (z1 - z0) * 0.5f;
        m.vertices = new[]
        {
            new Vector3(-hx, 0f, -hz), new Vector3(-hx, 0f, hz),
            new Vector3(hx, 0f, hz), new Vector3(hx, 0f, -hz)
        };
        m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        m.RecalculateNormals();
        m.RecalculateBounds();
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = m;
        var mr = go.AddComponent<MeshRenderer>();
        mr.enabled = false;
    }

    private static void BuildLights(Transform parent)
    {
        var ta = _lightsAsset != null ? _lightsAsset : Resources.Load<TextAsset>(LightsResource);
        if (ta == null)
        {
            Debug.LogWarning("[TracenMap] lights 资源缺失 Resources/" + LightsResource);
            return;
        }
        JObject obj = JObject.Parse(ta.text);
        JArray arr = (JArray)obj["lights"];
        if (arr == null) return;

        var holder = new GameObject("Lights");
        holder.transform.SetParent(parent, false);
        var list = new List<Light>(arr.Count);

        foreach (JToken t in arr)
        {
            float e = (float)t["e"];
            if (e <= 0.001f) continue;
            string type = (string)t["t"] ?? "POINT";
            var p = (JArray)t["p"]; var f = (JArray)t["f"]; var u = (JArray)t["u"]; var c = (JArray)t["c"];
            Vector3 pos = new Vector3((float)p[0], (float)p[1], (float)p[2]);
            Vector3 fwd = new Vector3((float)f[0], (float)f[1], (float)f[2]);
            Vector3 up = new Vector3((float)u[0], (float)u[1], (float)u[2]);
            Color col = new Color((float)c[0], (float)c[1], (float)c[2], 1f);

            var go = new GameObject((string)t["n"] ?? "light");
            go.transform.SetParent(holder.transform, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.color = col;
            l.shadows = LightShadows.None;

            if (type == "SUN")
            {
                l.type = LightType.Directional;
                l.intensity = e * 0.42f;
                l.shadows = LightShadows.Soft;
                go.transform.rotation = Quaternion.LookRotation(fwd.sqrMagnitude > 1e-8f ? fwd.normalized : Vector3.down, up.sqrMagnitude > 1e-8f ? up.normalized : Vector3.up);
                _sun = l;
                HasCustomSun = true;
                continue;
            }
            if (type == "SPOT")
            {
                l.type = LightType.Spot;
                l.range = Mathf.Clamp((float)t["r"] * 8f + 2f, 3f, 30f);
                l.intensity = e * 0.02f;
                float ss = t["ss"] != null ? (float)t["ss"] : 1.0f;
                l.spotAngle = Mathf.Clamp(ss * Mathf.Rad2Deg, 10f, 150f);
                if (t["sb"] != null) l.innerSpotAngle = Mathf.Clamp(l.spotAngle * (1f - (float)t["sb"]), 5f, l.spotAngle);
                go.transform.rotation = Quaternion.LookRotation(fwd.sqrMagnitude > 1e-8f ? fwd.normalized : Vector3.down, up.sqrMagnitude > 1e-8f ? up.normalized : Vector3.up);
            }
            else if (type == "AREA")
            {
                // URP has no realtime area light: use a point light sized from the area extent.
                l.type = LightType.Point;
                float sx = t["sx"] != null ? (float)t["sx"] : 0.5f;
                l.range = Mathf.Clamp(sx * 1.6f + 2f, 3f, 30f);
                l.intensity = e * 0.012f;
                l.shadows = LightShadows.None;
            }
            else
            {
                l.type = LightType.Point;
                float r = t["r"] != null ? (float)t["r"] : 0.2f;
                l.range = Mathf.Clamp(r * 10f, 2f, 25f);
                l.intensity = e * 0.02f;
            }
            l.enabled = false;
            list.Add(l);
        }

        var culler = holder.AddComponent<TracenLightCuller>();
        culler.lights = list.ToArray();
        culler.maxActive = ActiveLightBudget;
        culler.ApplyNow();
        LastLightCount = list.Count;
        Debug.LogWarning("[TracenMap] lights active-pool=" + list.Count + " (source=" + arr.Count + ")");
    }

    private static bool IsGroundName(string n)
    {
        return n.StartsWith("turf", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("dirt", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("base_lm", StringComparison.OrdinalIgnoreCase);
    }

    private static void BuildColliders(Transform root)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int n = 0, skipTiny = 0, skipHuge = 0, skipGround = 0, skipExisting = 0;
        Colliders.Clear();
        var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
        foreach (var mr in renderers)
        {
            if (!mr.enabled) continue;
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null) continue;
            var mesh = mf.sharedMesh;
            if (mesh == null) continue;
            string nm = mesh.name ?? "";
            if (IsGroundName(nm)) { skipGround++; continue; } // InstallGround adds its own colliders
            var existing = mf.GetComponent<Collider>();
            if (existing != null) { var emc = existing as MeshCollider; if (emc != null) Colliders.Add(emc); skipExisting++; continue; }
            Vector3 s = mr.bounds.size;
            float mx = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            if (mx > 600f) { skipHuge++; continue; }     // ground datum / hills / city road planes
            if (mx < 0.3f || s.y < 0.15f) { skipTiny++; continue; } // tiny props & flat decals
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            Colliders.Add(mc);
            n++;
        }
        Physics.SyncTransforms();
        sw.Stop();
        LastColliderCount = n;
        Debug.LogWarning("[TracenMap] colliders=" + n + " skipTiny=" + skipTiny + " skipHuge=" + skipHuge + " skipGround=" + skipGround + " skipExisting=" + skipExisting + " ms=" + sw.ElapsedMilliseconds);
    }
}
