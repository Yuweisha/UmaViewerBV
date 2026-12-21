using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StadiumMapProbe
{
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var holder = new GameObject("ProbeWorld");
        var map = TracenAcademyMap.Build(holder.transform);
        if (map == null) { Debug.LogError("[Probe] BUILD_FAIL"); EditorApplication.Exit(3); return; }

        var renderers = map.GetComponentsInChildren<Renderer>(true);
        var meshRenderers = map.GetComponentsInChildren<MeshRenderer>(true);
        int slots = 0, nullMat = 0, pink = 0;
        string shaderName = "none";
        foreach (var mr in meshRenderers)
        {
            var mats = mr.sharedMaterials;
            foreach (var m in mats)
            {
                slots++;
                if (m == null) { nullMat++; continue; }
                var sh = m.shader;
                if (sh == null || sh.name.Contains("Error") || sh.name == "Hidden/InternalErrorShader") pink++;
                else if (shaderName == "none") shaderName = sh.name;
            }
        }
        // triangle/vertex totals via MeshFilter
        long tris = 0;
        var seen = new HashSet<Mesh>();
        var mfs = map.GetComponentsInChildren<MeshFilter>(true);
        long uniqVerts = 0, uniqTris = 0;
        foreach (var mf in mfs)
        {
            var m = mf.sharedMesh;
            if (m == null) continue;
            int sub = m.subMeshCount;
            for (int s = 0; s < sub; s++) tris += (long)m.GetIndexCount(s) / 3;
            if (seen.Add(m))
            {
                uniqVerts += m.vertexCount;
                for (int s = 0; s < sub; s++) uniqTris += (long)m.GetIndexCount(s) / 3;
            }
        }
        // bounds
        Bounds b = new Bounds(); bool has = false;
        foreach (var r in renderers) { if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds); }
        int lights = map.GetComponentsInChildren<Light>(true).Length;
        int enabledLights = map.GetComponentsInChildren<Light>(true).Count(l => l.enabled);
        int cullers = map.GetComponentsInChildren<TracenLightCuller>(true).Length;

        Debug.LogWarning("[Probe] map=" + map.name + " prefabs=" + TracenAcademyMap.LastPrefabCount +
            " renderers=" + renderers.Length + " meshFilters=" + mfs.Length + " matsSlots=" + slots +
            " nullMat=" + nullMat + " pink=" + pink + " shader=" + shaderName +
            " tris=" + tris + " uniqTris=" + uniqTris + " uniqVerts=" + uniqVerts +
            " boundsMin=" + b.min.ToString("F1") + " boundsMax=" + b.max.ToString("F1") +
            " lights=" + lights + " enabledLights=" + enabledLights + " culler=" + cullers +
            " spawn=" + TracenAcademyMap.GetSpawn(holder.transform).ToString("F2") +
            " hasSun=" + TracenAcademyMap.HasCustomSun + " renderSettingsSun=" + (RenderSettings.sun != null ? RenderSettings.sun.name : "null"));

        var camGo = new GameObject("ProbeCam");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 60f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 3000f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.62f, 0.74f, 0.88f);
        Vector3 spawn = TracenAcademyMap.GetSpawn(holder.transform);
        camGo.transform.position = spawn + new Vector3(0f, 1.7f, 0f);
        camGo.transform.rotation = Quaternion.LookRotation(new Vector3(-0.09f, 0f, -0.996f));
        var culler = map.GetComponentInChildren<TracenLightCuller>(true);
        if (culler != null) { culler.ApplyNow(); culler.ApplyNow(); }
        enabledLights = map.GetComponentsInChildren<Light>(true).Count(l => l.enabled);
        Debug.LogWarning("[Probe] after-cull enabledLights=" + enabledLights);
        TracenAcademyMap.ApplyEnvironment(cam);
        var ov = Physics.OverlapSphere(spawn + new Vector3(0f, 1f, 0f), 4f);
        Debug.LogWarning("[Probe] colliders=" + TracenAcademyMap.LastColliderCount + " skybox=" + (RenderSettings.skybox != null ? RenderSettings.skybox.name : "null") +
            " camClear=" + cam.clearFlags + " ambientMode=" + RenderSettings.ambientMode + " overlap4m=" + ov.Length);
        foreach (var c in ov)
        {
            var mc = c as MeshCollider;
            Debug.LogWarning("[Probe] col " + c.name + " mesh=" + (mc != null && mc.sharedMesh != null ? mc.sharedMesh.name + " readable=" + mc.sharedMesh.isReadable : "null") + " bounds=" + c.bounds.center.ToString("F1") + "/" + c.bounds.size.ToString("F1") + " enabled=" + c.enabled);
        }
        foreach (var dirv in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
        {
            var hs = Physics.CapsuleCastAll(spawn + Vector3.up * 0.6f, spawn + Vector3.up * 1.45f, 0.3f, dirv, 10f);
            Debug.LogWarning("[Probe] capsule " + dirv + " hits=" + hs.Length + (hs.Length > 0 ? " first=" + hs[0].collider.name + " d=" + hs[0].distance.ToString("F2") : ""));
        }
        // stair diagnostics: ray down at first left-flight tread
        foreach (var q in new[] { new Vector3(-2.2f, 0.62f, -121.8f), new Vector3(-2.2f, 0.62f, -122.6f), new Vector3(-1.5f, 0.62f, -122.0f) })
        {
            var hh = Physics.RaycastAll(q, Vector3.down, 3.5f);
            string s = "";
            foreach (var h2 in hh) s += "[" + h2.collider.name + " y=" + h2.point.y.ToString("F2") + " n=" + h2.normal.y.ToString("F2") + "] ";
            Debug.LogWarning("[Probe] stairRay " + q.ToString("F1") + " hits=" + hh.Length + " " + s);
        }
        foreach (var mc in map.GetComponentsInChildren<MeshCollider>(true))
            if (mc.name.IndexOf("Dogleg", System.StringComparison.OrdinalIgnoreCase) >= 0)
                Debug.LogWarning("[Probe] doglegCol " + mc.name + " bounds=" + mc.bounds.center.ToString("F1") + "/" + mc.bounds.size.ToString("F1") + " enabled=" + mc.enabled + " sharedMesh=" + (mc.sharedMesh != null ? mc.sharedMesh.name + " " + mc.sharedMesh.bounds.center.ToString("F1") + "/" + mc.sharedMesh.bounds.size.ToString("F1") : "null"));
        {
            var hh = Physics.RaycastAll(new Vector3(-2.2f, 16f, -121.8f), Vector3.down, 30f);
            string s = "";
            foreach (var h2 in hh) s += "[" + h2.collider.name + " y=" + h2.point.y.ToString("F2") + " n=" + h2.normal.y.ToString("F2") + "] ";
            Debug.LogWarning("[Probe] stairRayHigh hits=" + hh.Length + " " + s);
        }
        Render(cam, "tracen_probe_ground.png");

        camGo.transform.position = new Vector3(0f, 1200f, -1650f);
        camGo.transform.LookAt(new Vector3(0f, 0f, -120f));
        if (culler != null) culler.ApplyNow();
        Render(cam, "tracen_probe_overview.png");

        // ground probe: which meshes match InstallGround prefix & does a ray at spawn hit
        var gl = new List<string>();
        foreach (var mf in mfs)
        {
            var sm = mf.sharedMesh;
            if (sm == null) continue;
            var n = sm.name ?? "";
            if (n.StartsWith("turf", System.StringComparison.OrdinalIgnoreCase) || n.StartsWith("dirt", System.StringComparison.OrdinalIgnoreCase) || n.StartsWith("base_lm", System.StringComparison.OrdinalIgnoreCase))
            {
                gl.Add(n + "@" + mf.transform.position.ToString("F0"));
                if (mf.GetComponent<MeshCollider>() == null) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = sm; }
            }
        }
        Physics.SyncTransforms();
        RaycastHit hit;
        Vector3 origin = new Vector3(spawn.x, 1.05f, spawn.z);
        bool h = Physics.Raycast(origin, Vector3.down, out hit, 2f);
        Debug.LogWarning("[Probe] groundMeshes=" + gl.Count + " [" + string.Join(";", gl.Take(8)) + "] rayHit=" + h +
            (h ? " p=" + hit.point.ToString("F2") + " n=" + hit.normal.ToString("F2") + " c=" + hit.collider.name : ""));
        Debug.LogWarning("[Probe] DONE_OK");
    }

    static void Render(Camera cam, string file)
    {
        int W = 960, H = 540;
        var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
        rt.antiAliasing = 1;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        string outPng = Path.GetFullPath(file);
        File.WriteAllBytes(outPng, tex.EncodeToPNG());
        Debug.LogWarning("[Probe] RENDERED " + outPng + " bytes=" + new FileInfo(outPng).Length);
    }
}
