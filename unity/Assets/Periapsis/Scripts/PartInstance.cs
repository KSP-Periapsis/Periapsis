using UnityEngine;
using Periapsis.Data.Model;
using Periapsis.Data.Config;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Wrapper for a loaded part instance.
    /// Holds the part config, model data, and Unity GameObject.
    /// </summary>
    public class PartInstance
    {
        public ConfigFile Config { get; }
        public ModelExtract Model { get; }
        public GameObject GameObject { get; }

        public PartInstance(ConfigFile config, ModelExtract model, GameObject gameObject)
        {
            Config = config;
            Model = model;
            GameObject = gameObject;
        }

        /// <summary>Show the part (enable renderer).</summary>
        public void Show()
        {
            if (GameObject != null)
                GameObject.SetActive(true);
        }

        /// <summary>Hide the part (disable renderer).</summary>
        public void Hide()
        {
            if (GameObject != null)
                GameObject.SetActive(false);
        }

        /// <summary>Destroy the part GameObject.</summary>
        public void Destroy()
        {
            if (GameObject != null)
            {
                Object.Destroy(GameObject);
            }
        }
    }
}
