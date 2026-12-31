using UnityEngine;

[ExecuteAlways]
public class FakeSunController : MonoBehaviour
{
    public Color sunColor = new Color(0.8f, 0.95f, 1.0f, 1.0f);
    [Min(0.1f)] public float radius = 12f;
    [Range(0f, 5f)] public float intensity = 1.2f;

    private static readonly int SunPosId       = Shader.PropertyToID("_FakeSunPos");
    private static readonly int SunColorId     = Shader.PropertyToID("_FakeSunColor");
    private static readonly int SunRadiusId    = Shader.PropertyToID("_FakeSunRadius");
    private static readonly int SunIntensityId = Shader.PropertyToID("_FakeSunIntensity");
    private static readonly int SunActiveId    = Shader.PropertyToID("_FakeSunActive");

    private void OnEnable()
    {
        PushGlobals();
    }

    private void Update()
    {
        PushGlobals();
    }

    private void OnDisable()
    {
        Shader.SetGlobalFloat(SunActiveId, 0f);
    }

    private void PushGlobals()
    {
        Shader.SetGlobalVector(SunPosId, transform.position);
        Shader.SetGlobalColor(SunColorId, sunColor);
        Shader.SetGlobalFloat(SunRadiusId, radius);
        Shader.SetGlobalFloat(SunIntensityId, intensity);
        Shader.SetGlobalFloat(SunActiveId, 1f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = sunColor;
        Gizmos.DrawWireSphere(transform.position, radius);
        Gizmos.DrawSphere(transform.position, 0.2f);
    }
}