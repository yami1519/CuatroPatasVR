using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CuatroPatasVR.Comun
{
    /// <summary>
    /// Genera BoxColliders ajustados en edificios del pueblo y carros en tiempo de ejecución
    /// sin tocar PuebloVR.unity ni bloquear la casa habitable del jugador.
    /// </summary>
    public sealed class ColisionesPuebloRuntime : MonoBehaviour
    {
        private static readonly string[] BuildingPrefixes =
        {
            "building-type-",
            "Edificio ",
            "House fab",
            "High Poly House",
            "casa1",
            "Farm_house",
            "Simple Building",
            "Building55",
            "Rv_Building"
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachIfGameplayScene(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            AttachIfGameplayScene(scene);
        }

        private static void AttachIfGameplayScene(Scene scene)
        {
            if (!scene.IsValid())
                return;

            if (string.Equals(scene.name, "Menu", StringComparison.OrdinalIgnoreCase))
                return;

            bool isGameplay =
                scene.name.IndexOf("Pueblo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                FindAnyObjectByType<PCWalkController>() != null ||
                FindAnyObjectByType<CarTrafficMover>() != null ||
                FindAnyObjectByType<HouseManager>() != null;

            if (!isGameplay)
                return;

            if (FindAnyObjectByType<ColisionesPuebloRuntime>() != null)
                return;

            var go = new GameObject("ColisionesPuebloRuntime");
            go.AddComponent<ColisionesPuebloRuntime>();
        }

        private void Start()
        {
            AddBuildingColliders();
            AddTrafficCarColliders();
        }

        private static void AddBuildingColliders()
        {
            Transform casaRoot = GameObject.Find("Casa")?.transform;
            Collider zonaCasa = GameObject.Find("ZonaCasa")?.GetComponent<Collider>();
            GameObject puebloRoot = GameObject.Find("Pueblo Kenney (1)");
            if (puebloRoot == null)
                return;

            var candidates = new List<Transform>();
            Transform casasGroup = FindNamedChild(puebloRoot.transform, "Casas");
            if (casasGroup != null)
            {
                foreach (Transform child in casasGroup)
                {
                    if (child != null)
                        candidates.Add(child);
                }
            }

            foreach (Transform tf in puebloRoot.GetComponentsInChildren<Transform>(true))
            {
                if (tf != null && tf != puebloRoot.transform && IsBuildingName(tf.name))
                    candidates.Add(tf);
            }

            var processed = new HashSet<Transform>();
            foreach (Transform tf in candidates)
            {
                if (tf == null || processed.Contains(tf) || HasAncestorInSet(tf, processed))
                    continue;
                if (casaRoot != null && (tf == casaRoot || tf.IsChildOf(casaRoot)))
                    continue;

                if (tf.GetComponentInChildren<Collider>(true) != null)
                {
                    processed.Add(tf);
                    continue;
                }

                if (!ComputeLocalMeshBounds(tf, out Bounds localBounds))
                    continue;

                Vector3 absScale = new Vector3(
                    Mathf.Abs(tf.lossyScale.x),
                    Mathf.Abs(tf.lossyScale.y),
                    Mathf.Abs(tf.lossyScale.z));
                Vector3 worldSize = Vector3.Scale(localBounds.size, absScale);

                if (worldSize.x < 1f || worldSize.z < 1f || worldSize.y < 1.5f ||
                    worldSize.x > 40f || worldSize.z > 40f)
                    continue;

                Vector3 worldCenter = tf.TransformPoint(localBounds.center);
                if (zonaCasa != null && zonaCasa.bounds.Contains(worldCenter))
                    continue;

                var box = tf.gameObject.AddComponent<BoxCollider>();
                box.center = localBounds.center;
                box.size = new Vector3(localBounds.size.x * 0.95f, localBounds.size.y, localBounds.size.z * 0.95f);
                processed.Add(tf);
            }
        }

        private static void AddTrafficCarColliders()
        {
            foreach (CarTrafficMover car in FindObjectsByType<CarTrafficMover>(FindObjectsSortMode.None))
            {
                if (car == null || car.GetComponentInChildren<Collider>(true) != null)
                    continue;

                if (!ComputeLocalMeshBounds(car.transform, out Bounds b) || b.size.sqrMagnitude < 0.25f)
                    b = new Bounds(new Vector3(0f, 0.7f, 0f), new Vector3(1.6f, 1.2f, 3.6f));

                var box = car.gameObject.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = b.size * 0.88f;
            }
        }

        private static bool ComputeLocalMeshBounds(Transform root, out Bounds combined)
        {
            bool initialized = false;
            combined = default;

            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf == null || mf.sharedMesh == null)
                    continue;

                Bounds mb = mf.sharedMesh.bounds;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;

                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 worldCorner = mf.transform.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                            Vector3 localCorner = root.InverseTransformPoint(worldCorner);
                            if (!initialized)
                            {
                                combined = new Bounds(localCorner, Vector3.zero);
                                initialized = true;
                            }
                            else
                            {
                                combined.Encapsulate(localCorner);
                            }
                        }
                    }
                }
            }

            return initialized;
        }

        private static Transform FindNamedChild(Transform root, string exactName)
        {
            foreach (Transform tf in root.GetComponentsInChildren<Transform>(true))
            {
                if (tf != root && string.Equals(tf.name, exactName, StringComparison.OrdinalIgnoreCase))
                    return tf;
            }
            return null;
        }

        private static bool IsBuildingName(string name)
        {
            foreach (string prefix in BuildingPrefixes)
            {
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool HasAncestorInSet(Transform tf, HashSet<Transform> set)
        {
            Transform p = tf.parent;
            while (p != null)
            {
                if (set.Contains(p))
                    return true;
                p = p.parent;
            }
            return false;
        }
    }
}
