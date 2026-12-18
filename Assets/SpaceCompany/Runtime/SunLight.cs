using System;
using SpaceCompany.Core.Time;
using UnityEngine;

namespace SpaceCompany.Runtime
{
    /// <summary>Points a directional light from the Sun's real direction for the game date, giving day and night.</summary>
    [RequireComponent(typeof(Light))]
    public sealed class SunLight : MonoBehaviour
    {
        [SerializeField] private Color nightAmbient = new Color(0.06f, 0.07f, 0.1f);

        private void OnEnable()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = nightAmbient;
        }

        public void UpdateSun(DateTime nowUtc)
        {
            var globe = GlobeContext.Instance;
            if (globe == null || globe.Georeference == null) return;
            Vector3 toSun = globe.EcefDirectionToWorld(Astronomy.SunDirectionEarthFixed(nowUtc));
            transform.rotation = Quaternion.LookRotation(-toSun);
        }
    }
}
