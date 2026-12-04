using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    public class UnityException : Exception { public UnityException(string message) : base(message) { } }
    public class SerializeField : Attribute { }
    public class HeaderAttribute : Attribute { public HeaderAttribute(string header) { } }
    public class TooltipAttribute : Attribute { public TooltipAttribute(string tooltip) { } }
    public class Object
    {
        public string name;
        public bool WasDestroyed;
        public static void Destroy(Object value)
        {
            if (value == null) return;
            value.WasDestroyed = true;
            if (value is GameObject go)
                foreach (var player in go.Components.OfType<Video.VideoPlayer>()) { player.Stop(); player.WasDestroyed = true; }
        }
    }
    public class Transform : Object
    {
        public Vector3 localScale, localPosition;
        public Quaternion localRotation = Quaternion.Euler(0, 0, 0);
        public void SetParent(Transform parent, bool worldPositionStays) { }
    }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        internal readonly List<MonoBehaviour> Components = new List<MonoBehaviour>();
        public GameObject(string name) { this.name = name; }
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var result = new T { gameObject = this };
            Components.Add(result);
            return result;
        }
    }
    public class Coroutine { internal IEnumerator Routine; internal bool Stopped; }
    public class MonoBehaviour : Object
    {
        private static readonly List<Coroutine> Pending = new List<Coroutine>();
        public GameObject gameObject;
        public bool isActiveAndEnabled = true;
        public Transform transform => gameObject.transform;
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            var co = new Coroutine { Routine = routine };
            if (routine.MoveNext()) Pending.Add(co);
            return co;
        }
        public void StopCoroutine(Coroutine co) { co.Stopped = true; }
        public static void EndFrame()
        {
            foreach (var co in Pending.ToArray())
                if (co.Stopped || !co.Routine.MoveNext()) Pending.Remove(co);
        }
    }
    public class WaitForEndOfFrame { }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => new Vector2();
        public static bool operator ==(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);
        public override bool Equals(object value) => value is Vector2 vector && this == vector;
        public override int GetHashCode() => HashCode.Combine(x, y);
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float sqrMagnitude => x * x + y * y + z * z;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
    }
    public struct Quaternion
    {
        private float _z, _w;
        public static Quaternion Euler(float x, float y, float z)
        {
            if (x != 0 || y != 0) throw new Exception("Only paperdoll tilt about Z is modeled");
            return new Quaternion { _z = Mathf.Sin(z * Mathf.Deg2Rad / 2), _w = Mathf.Cos(z * Mathf.Deg2Rad / 2) };
        }
        public static float Dot(Quaternion a, Quaternion b) => a._z * b._z + a._w * b._w;
    }
    public static class Mathf
    {
        public const float Deg2Rad = (float)(Math.PI / 180);
        public static float Clamp(float value, float low, float high) => Math.Min(high, Math.Max(low, value));
        public static float Clamp01(float value) => Clamp(value, 0, 1);
        public static float Abs(float value) => Math.Abs(value);
        public static float Sin(float value) => MathF.Sin(value);
        public static float Cos(float value) => MathF.Cos(value);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float SmoothStep(float a, float b, float t)
        { t = Clamp01(t); return Lerp(a, b, t * t * (3 - 2 * t)); }
        public static bool Approximately(float a, float b) => MathF.Abs(a - b) < 1e-6f;
        public static float MoveTowards(float a, float b, float delta) => MathF.Abs(b - a) <= delta ? b : a + MathF.Sign(b - a) * delta;
    }
    public static class Time
    {
        public static float unscaledTime, time, deltaTime, timeScale = 1;
        public static double realtimeSinceStartupAsDouble => unscaledTime;
        public static void Advance(float seconds) { unscaledTime += seconds; deltaTime = seconds * timeScale; time += deltaTime; }
    }
    public static class Application { public static bool isMobilePlatform; }
    public static class SystemInfo { public static int maxTextureSize = 8192; }
    public static class Debug
    {
        public static bool isDebugBuild = true;
        public static readonly List<string> Warnings = new List<string>();
        public static void LogWarning(object message) { Warnings.Add(message.ToString()); }
    }
    public enum RenderTextureFormat { ARGB32 }
    public enum RenderTextureReadWrite { sRGB }
    public enum FilterMode { Bilinear }
    public enum TextureWrapMode { Clamp }
    public class Sprite : Object { }
    public class Renderer : Object { }
    public class RenderTexture : Object
    {
        public static readonly List<RenderTexture> All = new List<RenderTexture>();
        public static bool FailCreate, ThrowConstruct;
        public static RenderTexture active;
        public readonly int width, height;
        public bool HasFrame, Released, Created;
        public bool useMipMap, autoGenerateMips;
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public int Content;
        public RenderTexture(int width, int height, int depth, RenderTextureFormat format, RenderTextureReadWrite readWrite)
        {
            if (ThrowConstruct) throw new UnityException("Simulated texture constructor failure");
            this.width = width; this.height = height; All.Add(this);
        }
        public bool Create() { if (FailCreate) return false; Created = true; Released = false; return true; }
        public bool IsCreated() => Created && !WasDestroyed;
        public void Lose() { Created = HasFrame = false; }
        public void Release()
        {
            if (Video.VideoPlayer.All.Any(p => !p.WasDestroyed && p.targetTexture == this))
                throw new Exception("A player still targets a released RT");
            if (Material.All.Any(m => !m.WasDestroyed && m.mainTexture == this))
                throw new Exception("A material still reads a released RT");
            Created = HasFrame = false;
            Released = true;
        }
    }
    public static class Graphics
    {
        public static bool FailBlit;
        public static void Blit(RenderTexture source, RenderTexture target)
        {
            RenderTexture.active = target;
            if (FailBlit) throw new UnityException("Simulated graphics context failure");
            if (source == null || !source.IsCreated() || !source.HasFrame || target == null || !target.IsCreated())
                throw new Exception("Copying an unrendered frame");
            target.HasFrame = true;
            target.Content = source.Content;
        }
    }
    public class Material : Object
    {
        public static readonly List<Material> All = new List<Material>();
        public Material() { All.Add(this); }
        public Object mainTexture;
        public readonly Dictionary<string, float> Floats = new Dictionary<string, float> { ["_PackedAlpha"] = 0 };
        public bool HasProperty(string property) => true;
        public void SetFloat(string property, float value) { Floats[property] = value; }
    }
}

namespace UnityEngine.Video
{
    public enum VideoRenderMode { RenderTexture }
    public enum VideoAudioOutputMode { None }
    public class VideoClip : UnityEngine.Object
    {
        public uint width = 320, height = 180;
        public double length = 5;
        public double frameRate = 30;
        public ulong frameCount = 150;
    }
    public class VideoPlayer : UnityEngine.MonoBehaviour
    {
        public delegate void EventHandler(VideoPlayer source);
        public delegate void FrameReadyEventHandler(VideoPlayer source, long frame);
        public delegate void ErrorEventHandler(VideoPlayer source, string message);
        public sealed class Callbacks
        {
            public EventHandler Prepared, Seek, End;
            public FrameReadyEventHandler Frame;
            public ErrorEventHandler Error;
        }
        public static readonly List<VideoPlayer> All = new List<VideoPlayer>();
        private static int _content;
        public VideoPlayer() { All.Add(this); }
        public bool playOnAwake, isPrepared, isPlaying, isLooping, waitForFirstFrame, sendFrameReadyEvents;
        public bool IsPreparing, PendingSeek, NativeOpen, canSetTime = true, canSetPlaybackSpeed = true, ThrowPrepare, ThrowPlay, ThrowSeek;
        private float _playbackSpeed = 1f;
        public float playbackSpeed
        {
            get => _playbackSpeed;
            set
            {
                if (!isPrepared || !canSetPlaybackSpeed) throw new Exception("Changing native speed without support or preparation");
                _playbackSpeed = value;
            }
        }
        public long frame = -1;
        private double _time, _seek;
        public double time
        {
            get => _time;
            set
            {
                if (ThrowSeek) throw new UnityEngine.UnityException("Simulated seek failure");
                if (!isPrepared || !canSetTime) throw new Exception("Seeking an unprepared/unseekable player");
                PendingSeek = true;
                _seek = value;
            }
        }
        private VideoClip _clip;
        public VideoClip clip
        {
            get => _clip;
            set { if (_clip != value) { Stop(); _clip = value; } }
        }
        public UnityEngine.RenderTexture targetTexture;
        public VideoRenderMode renderMode;
        public VideoAudioOutputMode audioOutputMode;
        public int PlayCount, PrepareCount, StopCount;
        public event EventHandler prepareCompleted, seekCompleted, loopPointReached;
        public event FrameReadyEventHandler frameReady;
        public event ErrorEventHandler errorReceived;
        public Callbacks CaptureCallbacks() => new Callbacks { Prepared = prepareCompleted, Seek = seekCompleted,
            End = loopPointReached, Frame = frameReady, Error = errorReceived };
        public void Prepare()
        {
            if (ThrowPrepare) throw new UnityEngine.UnityException("Simulated prepare failure");
            if (!GIC.Battle.ResidentVideoBudget.Contains(this)) throw new Exception("Unbudgeted native decoder");
            if (IsPreparing) throw new Exception("Duplicate Prepare while native prepare is pending");
            ++PrepareCount;
            isPrepared = false;
            IsPreparing = NativeOpen = true;
        }
        public void CompletePrepare()
        {
            if (!IsPreparing) return;
            IsPreparing = false;
            isPrepared = true;
            prepareCompleted?.Invoke(this);
        }
        public void CompleteSeek()
        {
            if (!PendingSeek) return;
            PendingSeek = false;
            _time = _seek;
            frame = (long)(_time * 30);
            seekCompleted?.Invoke(this);
        }
        public void Play()
        {
            if (ThrowPlay) throw new UnityEngine.UnityException("Simulated play failure");
            if (!isPrepared || PendingSeek || !GIC.Battle.ResidentVideoBudget.Contains(this))
                throw new Exception("Play before preparation/seek/budget completion");
            ++PlayCount;
            isPlaying = true;
        }
        public void Pause() { isPlaying = false; }
        public void Stop()
        {
            ++StopCount;
            isPlaying = isPrepared = IsPreparing = PendingSeek = NativeOpen = false;
            frame = -1;
            _time = 0;
        }
        public void SetProgress(double at) { _time = at; frame = (long)(at * 30); }
        public void EmitFrame(long? index = null)
        {
            if (!isPlaying || targetTexture == null || PendingSeek) throw new Exception("Unexpected video writer");
            if (!targetTexture.IsCreated()) targetTexture.Create();
            targetTexture.HasFrame = true;
            targetTexture.Content = ++_content;
            frame = index ?? frame + 1;
            if (sendFrameReadyEvents) frameReady?.Invoke(this, frame);
        }
        public void EmitEnd()
        {
            if (!isLooping) isPlaying = false;
            loopPointReached?.Invoke(this);
        }
        public void EmitError() => errorReceived?.Invoke(this, "Simulated codec failure");
    }
}
