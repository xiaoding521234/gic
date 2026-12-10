using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    internal sealed class BannerChestView : MonoBehaviour
    {
        private Transform _case, _hinge;
        private float _age = 1f;
        private bool _opening;

        internal void Build(Material timber, Material brass, Material iron)
        {
            _case = new GameObject("Favonius reliquary").transform;
            _case.SetParent(transform, false);
            _case.gameObject.layer = gameObject.layer;
            Part(_case, timber, new Vector3(0,.13f,0), new Vector3(.47f,.245f,.34f));
            Part(_case, iron, new Vector3(0,.251f,0), new Vector3(.435f,.018f,.309f));
            for (int i = -1; i <= 1; i += 2)
            {
                Part(_case, brass, new Vector3(i*.172f,.13f,0), new Vector3(.037f,.25f,.354f));
                Part(_case, brass, new Vector3(i*.199f,.028f,0), new Vector3(.08f,.055f,.364f));
            }
            _hinge = new GameObject("Chest hinge").transform;
            _hinge.SetParent(_case, false);
            _hinge.localPosition = new Vector3(0,.257f,.16f);
            _hinge.gameObject.layer = gameObject.layer;
            Part(_hinge, timber, new Vector3(0,.041f,-.16f), new Vector3(.49f,.085f,.355f));
            Part(_hinge, brass, new Vector3(0,.016f,-.192f), new Vector3(.498f,.028f,.30f));
            for (int i = -1; i <= 1; i += 2)
                Part(_hinge, brass, new Vector3(i*.172f,.052f,-.16f), new Vector3(.042f,.083f,.357f));
            Part(_hinge, brass, new Vector3(0,.006f,-.349f), new Vector3(.084f,.084f,.022f)).localRotation = Quaternion.Euler(0,0,45f);
            enabled = false;
        }

        internal void Reveal()
        {
            if (!gameObject.activeInHierarchy) return;
            _age = 0f;
            _case.localScale = Vector3.zero;
            enabled = true;
        }

        internal bool Open()
        {
            if (!Application.isPlaying || !gameObject.activeInHierarchy || _opening) return false;
            _opening = true;
            _age = 0f;
            enabled = true;
            return true;
        }

        private void LateUpdate()
        {
            _age += Time.deltaTime;
            if (_opening)
            {
                _hinge.localRotation = Quaternion.Euler(-112f * BuildingMotion.Smooth(_age / .32f), 0, 0);
                _case.localScale = Vector3.one * (1f - BuildingMotion.Smooth((_age - .54f) / .28f));
                if (_age >= .86f) Destroy(gameObject);
            }
            else
            {
                float u = Mathf.Clamp01((_age - .19f) / .32f);
                _case.localScale = Vector3.one * (BuildingMotion.Smooth(u) + .08f * Mathf.Sin(u * Mathf.PI));
                if (u >= 1f) enabled = false;
            }
        }

        private void OnDisable()
        {
            // Revealing an already present chest from fog must not restart its entrance.
            if (!_opening && _case != null)
            {
                _age = 1f;
                _case.localScale = Vector3.one;
            }
        }

        private Transform Part(Transform parent, Material material, Vector3 center, Vector3 size)
        {
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var collider = piece.GetComponent<Collider>();
            if (Application.isPlaying) { collider.enabled = false; Destroy(collider); }
            else DestroyImmediate(collider);
            piece.layer = gameObject.layer;
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = center;
            piece.transform.localScale = size;
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return piece.transform;
        }
    }
}
