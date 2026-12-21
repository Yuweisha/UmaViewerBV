using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class TracenBundleBuild
{
    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        int idx = Array.IndexOf(args, "-tracenBundleOut");
        string outDir = (idx >= 0 && idx + 1 < args.Length) ? args[idx + 1] : "Build/TracenBundleParts";
        outDir = Path.GetFullPath(outDir);
        Directory.CreateDirectory(outDir);

        const string root = "Assets/TracenAcademy";
        var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .Select(p => p.Replace("\\", "/"))
            .Where(p => !p.EndsWith(".meta"))
            .OrderBy(p => p)
            .ToArray();

        var prefabFiles = files.Where(f => f.IndexOf("/Prefabs/", StringComparison.Ordinal) >= 0 && f.EndsWith(".prefab")).ToArray();
        var modelFiles = files.Where(f => f.IndexOf("/Models/", StringComparison.Ordinal) >= 0 && f.EndsWith(".fbx")).ToArray();
        var matFiles = files.Where(f => f.IndexOf("/Materials/", StringComparison.Ordinal) >= 0).ToArray();
        var shaderFiles = files.Where(f => f.IndexOf("/Shaders/", StringComparison.Ordinal) >= 0).ToArray();
        var misc = files.Where(f => f.EndsWith("lights.json") || f.EndsWith("Sky.mat")).ToArray();

        var builds = new List<AssetBundleBuild>();
        var shared = new List<string>();
        shared.AddRange(matFiles); shared.AddRange(shaderFiles); shared.AddRange(misc);
        builds.Add(new AssetBundleBuild { assetBundleName = "tracen_shared.unity3d", assetNames = shared.ToArray() });

        var matched = new HashSet<string>();
        foreach (var pf in prefabFiles)
        {
            string slug = Path.GetFileNameWithoutExtension(pf);
            string model = modelFiles.FirstOrDefault(m => Path.GetFileNameWithoutExtension(m) == slug);
            var list = new List<string> { pf };
            if (model != null) { list.Add(model); matched.Add(model); }
            builds.Add(new AssetBundleBuild { assetBundleName = "tracen_" + slug + ".unity3d", assetNames = list.ToArray() });
        }
        var modelsWithoutPrefab = modelFiles.Where(m => !matched.Contains(m)).ToArray();
        Debug.LogWarning("[Bundle] prefabs=" + prefabFiles.Length + " models=" + modelFiles.Length + " matchedModels=" + matched.Count +
            " sharedAssets=" + shared.Count + " modelsWithoutPrefab=" + modelsWithoutPrefab.Length + " out=" + outDir);

        var manifest = BuildPipeline.BuildAssetBundles(outDir, builds.ToArray(),
            BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
        if (manifest == null) { Debug.LogError("[Bundle] BUILD_FAILED"); return; }
        long total = 0;
        foreach (var b in builds)
        {
            string p = Path.Combine(outDir, b.assetBundleName);
            long sz = File.Exists(p) ? new FileInfo(p).Length : -1;
            if (sz > 0) total += sz;
            Debug.LogWarning("[Bundle] part " + b.assetBundleName + " size=" + sz);
        }
        Debug.LogWarning("[Bundle] totalPartsSize=" + total);

        // verify: load shared then all region bundles & instantiate one prefab per bundle
        var sharedAb = AssetBundle.LoadFromFile(Path.Combine(outDir, "tracen_shared.unity3d"));
        Debug.LogWarning("[Bundle] verify shared=" + (sharedAb != null) + " sharedAssets=" + (sharedAb != null ? sharedAb.GetAllAssetNames().Length : -1));
        int bundlesOk = 0, prefabsOk = 0, badMat = 0, rendTotal = 0; string shName = "none";
        foreach (var b in builds)
        {
            if (b.assetBundleName == "tracen_shared.unity3d") continue;
            var ab = AssetBundle.LoadFromFile(Path.Combine(outDir, b.assetBundleName));
            if (ab == null) { Debug.LogWarning("[Bundle] verify LOAD_FAIL " + b.assetBundleName); continue; }
            bundlesOk++;
            foreach (var n in ab.GetAllAssetNames())
            {
                string low = n.ToLowerInvariant();
                if (!(low.EndsWith(".prefab") && low.Contains("/prefabs/"))) continue;
                var pf = ab.LoadAsset<GameObject>(n);
                if (pf == null) { Debug.LogWarning("[Bundle] verify PREFAB_NULL " + b.assetBundleName + " " + n); continue; }
                prefabsOk++;
                if (prefabsOk <= 3 || b.assetBundleName.Contains("fountain"))
                {
                    var inst = UnityEngine.Object.Instantiate(pf);
                    var rs = inst.GetComponentsInChildren<Renderer>(true);
                    rendTotal += rs.Length;
                    foreach (var r in rs)
                        foreach (var m in r.sharedMaterials)
                        {
                            if (m == null) { badMat++; continue; }
                            if (shName == "none") shName = m.shader != null ? m.shader.name : "null";
                        }
                    UnityEngine.Object.DestroyImmediate(inst);
                }
            }
        }
        Debug.LogWarning("[Bundle] verify ok bundles=" + bundlesOk + " prefabs=" + prefabsOk + " sampleRenderers=" + rendTotal + " shader=" + shName + " badMat=" + badMat);
        foreach (var b in builds) { }
        AssetBundle.UnloadAllAssetBundles(true);
        Debug.LogWarning("[Bundle] DONE");
    }
}
