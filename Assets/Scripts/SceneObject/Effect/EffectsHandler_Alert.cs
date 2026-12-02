using UnityEngine;

public partial class EffectsHandler
{
    private const string AlertGroupName = "Alert";

    private AlertEffectData alertData;
    private Transform alertMarker;
    private Vector3 alertMarkerScale;
    private float alertTimer = -1f;


    /// <summary>Creates the alert marker under Effects/Alert when there is alert data and an IAlertable.</summary>
    private void SetupAlert()
    {
        AlertEffectData data = effectsData.Alert;
        if (data == null || data.Prefab == null || alertable == null || sceneObject == null)
            return;

        alertData = data;
        alertMarker = InstantiateEffect(data.Prefab, GetEffectGroup(AlertGroupName));
        alertMarkerScale = data.Prefab.localScale;
        HideAlert();

        alertable.AlertedEvent += OnAlertedMarker;
    }

    private void TeardownAlert()
    {
        if (alertData == null)
            return;

        alertable.AlertedEvent -= OnAlertedMarker;
        DestroyInstance(alertMarker);

        alertMarker = null;
        alertData = null;
        alertTimer = -1f;
    }

    /// <summary>Hides the marker immediately.</summary>
    private void HideAlert()
    {
        alertTimer = -1f;

        if (alertMarker != null)
            alertMarker.gameObject.SetActive(false);
    }

    /// <summary>Restarts the marker from the start of its pop in.</summary>
    private void OnAlertedMarker()
    {
        alertTimer = 0f;
        alertMarker.gameObject.SetActive(true);
        PlaceAlert(0f);
    }

    /// <summary>Advances the marker through pop in, settle, hold and shrink, then hides it.</summary>
    private void UpdateAlert(float deltaTime)
    {
        if (alertData == null || alertTimer < 0f)
            return;

        alertTimer += deltaTime;

        if (!TryGetAlertScale(alertTimer, out float scale))
        {
            HideAlert();
            return;
        }

        PlaceAlert(scale);
    }

    /// <summary>Places the marker above the Bounds top at the given scale multiplier.</summary>
    private void PlaceAlert(float scale)
    {
        Bounds bounds = sceneObject.Bounds;
        Vector3 position = new Vector3(bounds.center.x, bounds.max.y + alertData.HeightOffset, bounds.center.z);

        SetWorldPose(alertMarker, position, alertMarkerScale * scale);
    }

    /// <summary>The scale multiplier at a time since the alert. False once the shrink has finished.</summary>
    private bool TryGetAlertScale(float time, out float scale)
    {
        scale = 0f;

        if (time < alertData.PopInTime)
        {
            scale = Mathf.Lerp(0f, alertData.PopScale, time / alertData.PopInTime);
            return true;
        }

        time -= alertData.PopInTime;

        if (time < alertData.SettleTime)
        {
            scale = Mathf.Lerp(alertData.PopScale, 1f, time / alertData.SettleTime);
            return true;
        }

        time -= alertData.SettleTime;

        if (time < alertData.HoldTime)
        {
            scale = 1f;
            return true;
        }

        time -= alertData.HoldTime;

        if (time < alertData.ShrinkTime)
        {
            scale = Mathf.Lerp(1f, 0f, time / alertData.ShrinkTime);
            return true;
        }

        return false;
    }
}
