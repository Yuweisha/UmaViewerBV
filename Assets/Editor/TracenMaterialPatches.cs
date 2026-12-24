using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class TracenMaterialPatches
{
    [Serializable] public class PatNoise { public float scale; public float detail; public float roughness; public float distortion; }
    [Serializable] public class PatternEl { public float pos; public float[] color; }
    [Serializable] public class Pattern
    {
        public string kind; public float fac; public PatNoise noise; public List<PatternEl> els;
    }
    [Serializable] public class Spec { public string name; public Pattern pattern; }
    [Serializable] public class SpecList { public List<Spec> specs; }

    static string Sanitize(string n)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in n)
            sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
        var s = sb.ToString();
        return s.Length > 80 ? s.Substring(0, 80) : s;
    }

    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        int idx = Array.IndexOf(args, "-matSpec");
        if (idx < 0 || idx + 1 >= args.Length) { Debug.LogError("[MatPatch] missing -matSpec"); return; }
        string jsonPath = Path.GetFullPath(args[idx + 1]);
        string raw = File.ReadAllText(jsonPath);
        var list = JsonUtility.FromJson<SpecList>("{\"specs\":" + raw + "}");

        var mats = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/TracenAcademy/Materials" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) continue;
            string fileName = Path.GetFileNameWithoutExtension(path);
            if (!mats.ContainsKey(m.name)) mats[m.name] = m;
            if (!mats.ContainsKey(fileName)) mats[fileName] = m;
        }
        Debug.LogWarning("[MatPatch] specs=" + list.specs.Count + " materials=" + mats.Count);

        int changed = 0, notFound = 0, rampNoNoise = 0;
        foreach (var s in list.specs)
        {
            var p = s.pattern;
            if (p == null) continue;
            bool isMixOrRamp = p.kind == "mix" || p.kind == "ramp";
            bool noiseOn = p.noise != null && p.noise.scale > 0f;
            float fac = 0.5f;
            if (p.kind == "mix" && !noiseOn && p.fac > 0f) fac = p.fac;
            if (p.kind == "ramp" && !noiseOn) rampNoNoise++;
            if (!isMixOrRamp) continue;

            string key = Sanitize(s.name);
            if (!mats.TryGetValue(s.name, out var mat) && !mats.TryGetValue(key, out mat)) { notFound++; continue; }
            bool dirty = false;
            float wantOn = noiseOn ? 1f : 0f;
            if (mat.HasProperty("_PatNoiseOn") && Mathf.Abs(mat.GetFloat("_PatNoiseOn") - wantOn) > 0.001f) { mat.SetFloat("_PatNoiseOn", wantOn); dirty = true; }
            if (mat.HasProperty("_PatFac") && Mathf.Abs(mat.GetFloat("_PatFac") - fac) > 0.001f) { mat.SetFloat("_PatFac", fac); dirty = true; }
            if (dirty) { EditorUtility.SetDirty(mat); changed++; }
        }
        AssetDatabase.SaveAssets();
        Debug.LogWarning("[MatPatch] changed=" + changed + " notFound=" + notFound + " rampNoNoise=" + rampNoNoise + " DONE");
    }
}
