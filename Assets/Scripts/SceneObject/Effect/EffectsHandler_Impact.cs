using UnityEngine;

public partial class EffectsHandler
{
    private const string ImpactGroupName = "Impact";

    private ImpactEffectData impactData;
    private ParticleSystem bounceImpact;
    private ParticleSystem techImpact;


    /// <summary>Creates the impact particles under Effects/Impact when there is impact data with a bounce prefab and an IEnvironmentImpact.</summary>
    private void SetupImpact()
    {
        ImpactEffectData data = effectsData.Impact;
        if (data == null || data.BouncePrefab == null || environmentImpact == null)
            return;

        impactData = data;
        Transform group = GetEffectGroup(ImpactGroupName);

        bounceImpact = InstantiateEffect(data.BouncePrefab, group);
        techImpact = data.TechPrefab != null ? InstantiateEffect(data.TechPrefab, group) : bounceImpact;

        environmentImpact.ImpactEvent += OnImpact;
    }

    private void TeardownImpact()
    {
        if (impactData == null)
            return;

        environmentImpact.ImpactEvent -= OnImpact;

        if (techImpact != bounceImpact)
            DestroyInstance(techImpact);

        DestroyInstance(bounceImpact);

        bounceImpact = null;
        techImpact = null;
        impactData = null;
    }

    /// <summary>Emits a burst at the contact point, pointed along the surface normal and sized by impact speed.</summary>
    private void OnImpact(ImpactData impact)
    {
        ParticleSystem particle = impact.Result == ImpactResult.Tech ? techImpact : bounceImpact;
        if (particle == null)
            return;

        float range = impactData.MaxImpactSpeed - impactData.MinImpactSpeed;
        float t = range > 0f ? Mathf.Clamp01((impact.Speed - impactData.MinImpactSpeed) / range) : 1f;

        Transform target = particle.transform;
        target.SetPositionAndRotation(impact.Point, Quaternion.LookRotation(impact.Normal));
        target.localScale = Vector3.one * Mathf.Lerp(impactData.MinScale, impactData.MaxScale, t);

        particle.Emit(Mathf.RoundToInt(Mathf.Lerp(impactData.MinBurstCount, impactData.MaxBurstCount, t)));
    }
}
