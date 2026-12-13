using UnityEngine;

namespace Snowball
{
    internal sealed class BlackoutLighting
    {
        private readonly Light[] sceneLights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        private bool[] restoreLights;
        private Color sky, equator, ground;
        private float ambient, reflection;

        internal void SetActive(bool active)
        {
            if (active == (restoreLights != null))
                return;
            if (active)
            {
                restoreLights = new bool[sceneLights.Length];
                for (int i = 0; i < sceneLights.Length; i++)
                {
                    if (sceneLights[i] == null) continue;
                    restoreLights[i] = sceneLights[i].enabled;
                    sceneLights[i].enabled = false;
                }
                sky = RenderSettings.ambientSkyColor;
                equator = RenderSettings.ambientEquatorColor;
                ground = RenderSettings.ambientGroundColor;
                ambient = RenderSettings.ambientIntensity;
                reflection = RenderSettings.reflectionIntensity;
                RenderSettings.ambientSkyColor = RenderSettings.ambientEquatorColor = RenderSettings.ambientGroundColor = Color.black;
                RenderSettings.ambientIntensity = RenderSettings.reflectionIntensity = 0f;
            }
            else
            {
                for (int i = 0; i < sceneLights.Length; i++)
                    if (sceneLights[i] != null)
                        sceneLights[i].enabled = restoreLights[i];
                restoreLights = null;
                RenderSettings.ambientSkyColor = sky;
                RenderSettings.ambientEquatorColor = equator;
                RenderSettings.ambientGroundColor = ground;
                RenderSettings.ambientIntensity = ambient;
                RenderSettings.reflectionIntensity = reflection;
            }
        }
    }
}
