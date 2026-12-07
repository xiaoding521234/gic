using System;
using System.Collections;
using GIC.Data;
using GIC.Tool;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;
using UnityEngine.Video;

namespace GIC.UI
{
    [RequireComponent(typeof(RectMask2D))]
    public sealed class LobbyMapCover : MonoBehaviour
    {
        [SerializeField] private Image positionImage;
        [SerializeField] private RawImage videoStill;
        [SerializeField] private GameObject coverBadge;
        [SerializeField] private GameObject loadingIndicator;
        [SerializeField] private CanvasGroup opacity;

        private Coroutine _load;
        private AsyncOperationHandle _locations;
        private AsyncOperationHandle _asset;
        private VideoPlayer _decoder;
        private bool _decodeFailed;
        private RenderTexture _frame;
        private float _progress;

        internal bool IsAvailable => positionImage.sprite != null || videoStill.texture != null;
        internal bool IsFullyShown => _progress >= 1f;

        internal void Load(PositionConfig.PositionData position, TimePeriod period, Action onResolved)
        {
            Clear();
            if (position != null && isActiveAndEnabled)
            {
                loadingIndicator.SetActive(true);
                _load = StartCoroutine(LoadCover(position, period, onResolved));
            }
            else onResolved?.Invoke();
        }

        internal void SetVisible(bool visible)
        {
            positionImage.enabled = visible && positionImage.sprite != null;
            videoStill.enabled = visible && videoStill.texture != null;
            coverBadge.SetActive(visible && IsAvailable);
        }

        internal void SnapOpacity(bool visible) => SetProgress(visible ? 1f : 0f);

        internal void FinishLoading()
        {
            loadingIndicator.SetActive(false);
            SetVisible(_progress > 0f);
        }

        internal void FadeToward(bool visible, float delta)
        {
            if (_progress != (visible ? 1f : 0f))
                SetProgress(Mathf.MoveTowards(_progress, visible ? 1f : 0f, delta / 0.36f));
        }

        private void SetProgress(float progress)
        {
            _progress = progress;
            // Fade the cover over an already-rendered tactical layer, never through an empty viewport.
            opacity.alpha = Mathf.SmoothStep(0f, 1f, progress);
            SetVisible(progress > 0f);
        }

        private IEnumerator LoadCover(PositionConfig.PositionData position, TimePeriod period, Action onResolved)
        {
            // If only one time of day has artwork, use it for the same anchor at both times.
            for (int i = 0; i < 2; i++)
            {
                string address = position.GetBackgroundAddress(period);
                if (position.GetMediaType(period) == PositionMediaType.Video)
                {
                    VideoClip clip = null;
                    yield return LoadMedia<VideoClip>(address, asset => clip = asset);
                    if (clip != null) yield return DecodeStill(clip);
                    Release(ref _asset); // The captured frame no longer needs the clip.
                }
                else
                {
                    yield return LoadMedia<Sprite>(address, sprite => positionImage.sprite = sprite);
                    if (!IsAvailable) Release(ref _asset);
                }

                if (IsAvailable)
                {
                    FitArtwork();
                    break;
                }
                period = period == TimePeriod.Daytime ? TimePeriod.Night : TimePeriod.Daytime;
            }
            _load = null;
            onResolved?.Invoke();
        }

        private IEnumerator LoadMedia<T>(string address, Action<T> accept) where T : UnityEngine.Object
        {
            // Missing artwork is normal. Resolve the optional key before loading, and own both
            // handles locally so a map change can release them even before they complete.
            var locations = Addressables.LoadResourceLocationsAsync(address, typeof(T));
            _locations = locations;
            yield return locations;
            if (locations.Status == AsyncOperationStatus.Succeeded && locations.Result.Count > 0)
            {
                var asset = Addressables.LoadAssetAsync<T>(locations.Result[0]);
                _asset = asset;
                yield return asset;
                if (asset.Status == AsyncOperationStatus.Succeeded) accept(asset.Result);
            }
            Release(ref _locations);
        }

        private IEnumerator DecodeStill(VideoClip clip)
        {
            if (clip.width == 0 || clip.height == 0) yield break;
            if (_decoder == null)
            {
                _decoder = gameObject.AddComponent<VideoPlayer>();
                _decoder.playOnAwake = false;
                _decoder.renderMode = VideoRenderMode.RenderTexture;
                _decoder.audioOutputMode = VideoAudioOutputMode.None;
                _decoder.waitForFirstFrame = true;
                _decoder.isLooping = true;
                _decoder.errorReceived += (_, __) => _decodeFailed = true;
            }

            float scale = Mathf.Min(1f, 1024f / Math.Max(clip.width, clip.height));
            _frame = new RenderTexture(Mathf.Max(1, Mathf.RoundToInt(clip.width * scale)),
                Mathf.Max(1, Mathf.RoundToInt(clip.height * scale)), 0)
            {
                name = "Lobby Map Cover Frame",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            if (!_frame.Create())
            {
                ReleaseFrame();
                yield break;
            }

            _decodeFailed = false;
            _decoder.clip = clip;
            _decoder.targetTexture = _frame;
            _decoder.Prepare();
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!_decodeFailed && !_decoder.isPrepared && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (!_decodeFailed && _decoder.isPrepared)
            {
                _decoder.Play();
                deadline = Time.realtimeSinceStartup + 3f;
                int readyFrame = clip.frameCount > 1 ? 1 : 0;
                while (!_decodeFailed && _decoder.frame < readyFrame && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (!_decodeFailed && _decoder.frame >= readyFrame) videoStill.texture = _frame;
            }
            StopDecoder();
            if (videoStill.texture == null) ReleaseFrame();
        }

        private void OnRectTransformDimensionsChange() => FitArtwork();

        private void FitArtwork()
        {
            if (positionImage != null && positionImage.sprite != null)
            {
                Vector2 size = positionImage.sprite.rect.size;
                FillViewport(positionImage.rectTransform, size.x, size.y);
            }
            if (videoStill != null && videoStill.texture != null)
                FillViewport(videoStill.rectTransform, videoStill.texture.width, videoStill.texture.height);
        }

        private void FillViewport(RectTransform artwork, float width, float height)
        {
            var viewport = ((RectTransform)transform).rect;
            float zoom = Mathf.Max(viewport.width / width, viewport.height / height);
            artwork.sizeDelta = new Vector2(width * zoom, height * zoom);
        }

        private void StopDecoder()
        {
            if (_decoder == null) return;
            // Detach the render target before Stop so the last rendered frame stays visible.
            _decoder.targetTexture = null;
            _decoder.Stop();
            _decoder.clip = null;
        }

        private void ReleaseFrame()
        {
            if (_frame == null) return;
            _frame.Release();
            Destroy(_frame);
            _frame = null;
        }

        internal void Clear()
        {
            if (_load != null) StopCoroutine(_load);
            _load = null;
            loadingIndicator.SetActive(false);
            SetVisible(false);
            positionImage.sprite = null;
            videoStill.texture = null;
            StopDecoder();
            ReleaseFrame();
            Release(ref _asset);
            Release(ref _locations);
        }

        private void OnDisable() => Clear();

        private static void Release(ref AsyncOperationHandle handle)
        {
            if (handle.IsValid()) Addressables.Release(handle);
            handle = default;
        }
    }
}
