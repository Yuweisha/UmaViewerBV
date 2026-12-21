using UnityEngine;

/// <summary>
/// Keeps only the nearest N Tracen Academy lights enabled (URP supports a small
/// number of additional lights per object and caps visible lights per camera).
/// </summary>
public class TracenLightCuller : MonoBehaviour
{
    public Light[] lights;
    public int maxActive = 12;
    public float interval = 0.2f;
    public Transform focus;

    private float _timer;
    private int[] _pick;
    private float[] _pickDist;

    public void ApplyNow()
    {
        _timer = 0f;
        Refresh();
    }

    private void Update()
    {
        _timer -= Time.unscaledDeltaTime;
        if (_timer > 0f) return;
        _timer = interval;
        Refresh();
    }

    private void Refresh()
    {
        if (lights == null || lights.Length == 0) return;
        int n = lights.Length;
        int k = Mathf.Min(Mathf.Max(1, maxActive), n);
        if (_pick == null || _pick.Length != k)
        {
            _pick = new int[k];
            _pickDist = new float[k];
        }
        for (int i = 0; i < k; i++) { _pick[i] = -1; _pickDist[i] = float.MaxValue; }

        Transform cam = Camera.main != null ? Camera.main.transform : null;
        Vector3 fp = focus != null ? focus.position : (cam != null ? cam.position : transform.position);

        for (int i = 0; i < n; i++)
        {
            var l = lights[i];
            if (l == null) continue;
            float d = (l.transform.position - fp).sqrMagnitude;
            int worst = k - 1;
            if (d >= _pickDist[worst]) continue;
            _pick[worst] = i;
            _pickDist[worst] = d;
            for (int j = worst - 1; j >= 0 && _pickDist[j] > _pickDist[j + 1]; j--)
            {
                float td = _pickDist[j]; _pickDist[j] = _pickDist[j + 1]; _pickDist[j + 1] = td;
                int ti = _pick[j]; _pick[j] = _pick[j + 1]; _pick[j + 1] = ti;
            }
        }

        for (int i = 0; i < n; i++)
        {
            var l = lights[i];
            if (l == null) continue;
            l.enabled = false;
        }
        for (int i = 0; i < k; i++)
        {
            int idx = _pick[i];
            if (idx >= 0 && idx < n && lights[idx] != null) lights[idx].enabled = true;
        }
    }
}
