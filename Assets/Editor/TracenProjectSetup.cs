using UnityEditor;
using UnityEngine;

public static class TracenProjectSetup
{
    public static void CreateAssets()
    {
        const string dir = "Assets/TracenAcademy";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets", "TracenAcademy");

        string path = dir + "/Sky.mat";
        var sh = Shader.Find("Skybox/Procedural");
        Debug.LogWarning("[TracenSetup] skybox shader=" + (sh != null ? sh.name : "NULL"));
        if (sh == null) return;
        var m = new Material(sh);
        m.SetFloat("_SunSize", 0.045f);
        m.SetFloat("_SunSizeConvergence", 8f);
        m.SetFloat("_AtmosphereThickness", 1.05f);
        m.SetColor("_SkyTint", new Color(0.5f, 0.55f, 0.62f, 1f));
        m.SetColor("_GroundColor", new Color(0.42f, 0.44f, 0.4f, 1f));
        m.SetFloat("_Exposure", 1.25f);
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.LogWarning("[TracenSetup] sky created " + path);
    }
}
