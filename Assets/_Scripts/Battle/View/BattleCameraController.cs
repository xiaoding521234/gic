using System;
using System.Collections.Generic;
using UnityEngine;
using GIC.Framework;
namespace GIC.Battle
{
    /// <summary>
    /// 战场相机：跟随选中单位时，底座位于画面中心略下，仅为出屏的技能预览让位。
    /// 未选中时可自由平移；两种状态均保留 GestureHub 的板面短按和缩放。
    /// </summary>
    [DefaultExecutionOrder(BattleCameraController.FollowExecutionOrder)]
    public class BattleCameraController : MonoBehaviour, IGestureSurface
    {
        // 先完成单位的 LateUpdate 插值，再更新镜头，最后投影血条和飘字。
        internal const int FollowExecutionOrder = 100;

        [Header("俯角（度，固定）")]
        [SerializeField] private float _pitchDegrees = 55f;

        [Header("缩放")]
        [Tooltip("最近视轴距离（2026-09-22 拉近 12→4：全身立牌 2.5× 后允许贴近查看单位）")]
        [SerializeField] private float _minDistance = 4f;
        [Tooltip("最远视轴距离")]
        [SerializeField] private float _maxDistance = 60f;
        [Tooltip("每滚轮一格的缩放比例（0.925 = 每格拉近 7.5%；乘法缩放各级别手感一致。2026-09-12 用户反馈 0.85 太灵敏，减半）")]
        [SerializeField, Range(0.5f, 0.99f)] private float _scrollStep = 0.925f;
        [Tooltip("缩放平滑时间常数（秒）：实际距离向目标距离指数逼近，越小跟得越紧（0=瞬移）")]
        [SerializeField, Range(0f, 0.3f)] private float _zoomSmoothTau = 0.06f;

        [Header("平移")]
        [Tooltip("键盘平移速度 = 视轴距离 × 此系数（单位/秒）")]
        [SerializeField] private float _keyPanSpeedFactor = 0.35f;

        [Header("角色跟随")]
        [Tooltip("底座从屏幕中心向下偏移的视口高度比例（0.05 = 从上往下 55% 处）")]
        [SerializeField, Range(0f, 0.15f)] private float _followViewportDown = 0.05f;

        [Header("长距离瞄准")]
        [Tooltip("瞄准终点靠近视口边缘多少时让位（按视口比例，0.08 = 留 8% 余量）")]
        [SerializeField, Range(0f, 0.25f)] private float _aimViewportInset = 0.08f;
        [Tooltip("瞄准让位与恢复跟随构图的平滑时间常数（秒）；角色自身的跟随不做延迟")]
        [SerializeField, Range(0f, 0.3f)] private float _aimSmoothTau = 0.07f;

        [Header("边界")]
        [Tooltip("仅限制无选中单位时的手动平移（世界单位）；角色跟随和瞄准让位不受地图边界限制")]
        [SerializeField] private float _focusBounds = 9.5f;

        private Camera _camera;
        private float _distance = 35f;
        private float _targetDistance = 35f;   // 缩放目标距离（滚轮只改它，实际距离逐帧平滑逼近）
        private float _initialDistance = 35f;  // 初始视轴距离（InitFromTransform 从场景摆位捕获=缩放基准；
                                                // BattleOverheadBars 相机缩放跟随消费：放大=半速率跟随、
                                                // 缩小=下限不缩，2026-10-06 拍板）
        private Vector2 _boardHalfSize;
        private float _sceneDistance;
        private float MaxDistance => Mathf.Max(_maxDistance, Mathf.Max(_boardHalfSize.x, _boardHalfSize.y) * 3.2f);
        private Vector3 _focus;
        private Vector3? _grabPoint;
        private UnitView _followUnit;
        private Vector3? _aimWorld;
        private Vector3 _aimOffset;

        private bool HasFollowTarget => _followUnit != null && _followUnit.isActiveAndEnabled
            && !_followUnit.IsFogHidden && !_followUnit.IsDimensionHidden;

        // ── 手势层接线（docs/24 P3）──
        [Autowired] private GestureHub _gestureHub;
        // emitShortTap=true：短位移点击复合发射（2026-09-18 报障修复：漏传该参导致 HUD OnBoardTap 全链不触发，
        // 点立牌无反应；Map 同款写法。tap+pan 同体=docs/24 §7.10）
        private readonly DragRecognizer _dragRecognizer = new DragRecognizer(DragBeginMode.Immediate, emitShortTap: true);
        // 两指捏合缩放（2026-10-04 补接线：手机端无滚轮，战场此前只有滚轮一条缩放路；判定全在
        // PinchRecognizer/hub 晋升规则，本类只做相机响应——与大地图同款架构，docs/24 §5）
        private readonly PinchRecognizer _pinchRecognizer = new PinchRecognizer();
        private readonly List<GestureRecognizer> _recognizers = new List<GestureRecognizer>();
        private float _pinchStartDistance; // 捏合起手距离快照（比例基准=pinchStartDistance×张合比）

        /// <summary>当前视轴距离（探针/未来 UI 缩放按钮用）</summary>
        public float CurrentDistance => _distance;

        /// <summary>初始视轴距离（场景默认摆位推导——InitFromTransform 捕获；战斗期恒定=头顶条
        /// 相机缩放跟随的基准值）</summary>
        public float InitialDistance => _initialDistance;

        /// <summary>
        /// 板面短位移点击（docs/24 §7.10 tap+pan 同体：Immediate 拖拽面的点击由 DragRecognizer
        /// 的 ShortTap 复合发射；B6 正式 HUD 的立牌选中/瞄准拾取入口）。参数=屏幕坐标。
        /// </summary>
        public event Action<Vector2> OnBoardTap;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _recognizers.Add(_dragRecognizer);
            _recognizers.Add(_pinchRecognizer);
            _dragRecognizer.OnDragBegan += OnDragBeganHandler;
            _dragRecognizer.OnDragDelta += OnDragDeltaHandler;
            _dragRecognizer.OnShortTap += OnShortTapHandler;
            _pinchRecognizer.OnPinchBegan += OnPinchBeganHandler;
            _pinchRecognizer.OnPinchRatio += OnPinchRatioHandler;
            InitFromTransform();
        }

        private void OnPinchBeganHandler(float startDist, Vector2 midScreenPos)
        {
            _pinchStartDistance = _distance;
        }

        /// <summary>捏合缩放：保持原有构图锚点，不锚定捏合中点（与滚轮一致）。
        /// 直写实际距离并同步目标——跟手零缓动，且不污染滚轮平滑链。</summary>
        private void OnPinchRatioHandler(float ratio, Vector2 midScreenPos)
        {
            _distance = Mathf.Clamp(_pinchStartDistance * ratio, _minDistance, MaxDistance);
            _targetDistance = _distance;
            if (HasFollowTarget)
                _focus = GetFollowFocus(_followUnit.transform.position) + _aimOffset;
            ApplyTransform();
        }

        private void OnShortTapHandler(Vector2 screenPos)
        {
            OnBoardTap?.Invoke(screenPos);
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            Wargame.Instance?.Context?.Inject(this);
            if (_gestureHub == null)
            {
                Debug.LogWarning("[BattleCamera] GestureHub 未注入——手势层不可用（Wargame 未初始化？）");
                return;
            }
            _gestureHub.RegisterSurface(this);
        }

        private void OnDisable()
        {
            if (_gestureHub != null)
                _gestureHub.UnregisterSurface(this);
        }

        // ==================== IGestureSurface（docs/24 §4.4） ====================

        /// <summary>战场面无入场动画类自禁用场景：注册生命周期（OnEnable/OnDisable）即总开关</summary>
        public bool Enabled => true;

        /// <summary>战场世界面：指针准入恒真（UI 命中由 hub 门2 挡）</summary>
        public bool ShouldReceivePointer(in PointerEvent e) => true;

        public IReadOnlyList<GestureRecognizer> Recognizers => _recognizers;

        /// <summary>世界面：尊重 UI 命中门</summary>
        public bool BypassUIGate => false;

        /// <summary>游戏面：输入锁生效时冻结手势</summary>
        public bool IgnoresInputLocks => false;

        private void OnDragBeganHandler(Vector2 screenPos)
        {
            _grabPoint = !HasFollowTarget && TryGetBoardPoint(screenPos, out var grab) ? grab : (Vector3?)null;
        }

        private void OnDragDeltaHandler(Vector2 delta, Vector2 screenPos)
        {
            if (!HasFollowTarget && _grabPoint.HasValue && TryGetBoardPoint(screenPos, out var current))
                _focus = ClampManualFocus(_focus + (_grabPoint.Value - current));
        }

        /// <summary>
        /// 从相机当前变换推导初始状态（场景默认摆位即初始值，无硬编码双源）
        /// </summary>
        private void InitFromTransform()
        {
            if (_camera == null) return;
            // 屏幕中心射线交棋盘平面（y=0）= 注视点
            if (TryGetBoardPoint(_camera.pixelRect.center, out var boardPoint)) _focus = boardPoint;
            _distance = Mathf.Clamp(Vector3.Distance(transform.position, _focus), _minDistance, _maxDistance);
            _targetDistance = _distance;
            _initialDistance = _sceneDistance = _distance; // 缩放基准捕获（头顶条缩放跟随分母）
            ApplyTransform();
        }

        private void LateUpdate()
        {
            if (_camera == null || InputLocks.IsLocked) return;
            float dt = Time.unscaledDeltaTime;

            float scroll = Input.mouseScrollDelta.y;
            if (scroll != 0f && !GestureHub.HasScrollTarget(Input.mousePosition))
                Zoom(Mathf.Pow(_scrollStep, -scroll));

            if (!Mathf.Approximately(_distance, _targetDistance))
            {
                _distance = Mathf.Lerp(_distance, _targetDistance, Response(dt, _zoomSmoothTau));
                if (Mathf.Abs(_distance - _targetDistance) < 0.005f) _distance = _targetDistance;
            }

            if (HasFollowTarget)
            {
                var anchor = _followUnit.transform.position;
                var followFocus = GetFollowFocus(anchor);
                var desired = _aimWorld.HasValue ? FindAimOffset(anchor, followFocus, _aimWorld.Value) : Vector3.zero;
                _aimOffset = Vector3.Lerp(_aimOffset, desired, Response(dt, _aimSmoothTau));
                if ((_aimOffset - desired).sqrMagnitude < 0.000001f) _aimOffset = desired;
                _focus = followFocus + _aimOffset;
            }
            else
            {
                _aimOffset = Vector3.zero;
                // WASD 专供角色移动；方向键只在自由镜头下平移。
                var keyMove = Vector3.zero;
                if (Input.GetKey(KeyCode.UpArrow)) keyMove.z += 1f;
                if (Input.GetKey(KeyCode.DownArrow)) keyMove.z -= 1f;
                if (Input.GetKey(KeyCode.LeftArrow)) keyMove.x -= 1f;
                if (Input.GetKey(KeyCode.RightArrow)) keyMove.x += 1f;
                if (keyMove.sqrMagnitude > 0f)
                    _focus = ClampManualFocus(_focus + keyMove.normalized * (_keyPanSpeedFactor * _distance * dt));
            }

            ApplyTransform();
        }

        private static float Response(float dt, float tau) => tau > 0f ? 1f - Mathf.Exp(-dt / tau) : 1f;

        private Vector3 GetFollowFocus(Vector3 anchor)
        {
            if (_followViewportDown == 0f) return anchor;

            // 在同一水平面上补偿视轴点和视口锚点的落点差，缩放时构图不漂，也不额外抬高镜头。
            var axisPoint = transform.position + transform.forward * _distance;
            var ray = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f - _followViewportDown, 0f));
            var plane = new Plane(Vector3.up, axisPoint);
            if (!plane.Raycast(ray, out float enter)) return anchor;

            var offset = axisPoint - ray.GetPoint(enter);
            offset.y = 0f;
            return anchor + offset;
        }

        private Vector3 FindAimOffset(Vector3 anchor, Vector3 followFocus, Vector3 aim)
        {
            // 从不含瞄准偏移的常规跟随构图判断出屏，避免上一帧让位造成来回拉扯。
            var followShift = followFocus - transform.forward * _distance - transform.position;
            var aimInFollowView = aim - followShift;
            if (FitsAimFrame(aimInFollowView)) return Vector3.zero;

            var arm = aim - anchor;
            arm.y = 0f;
            var actorInFollowView = anchor - followShift;
            // 沿瞄准方向只移到足够看见终点；两者放不下时，优先保留角色。
            float lower = 0f, upper = 1f;
            for (int i = 0; i < 12; i++)
            {
                float fraction = (lower + upper) * 0.5f;
                var offset = arm * fraction;
                if (!FitsAimFrame(actorInFollowView - offset) || FitsAimFrame(aimInFollowView - offset))
                    upper = fraction;
                else
                    lower = fraction;
            }
            var padding = arm * upper;
            return FitsAimFrame(actorInFollowView - padding) ? padding : arm * lower;
        }

        private bool FitsAimFrame(Vector3 world)
        {
            var p = _camera.WorldToViewportPoint(world);
            float farSide = 1f - _aimViewportInset;
            return p.z >= _camera.nearClipPlane && p.z <= _camera.farClipPlane
                && p.x >= _aimViewportInset && p.x <= farSide
                && p.y >= _aimViewportInset && p.y <= farSide;
        }

        // ==================== 公共接口 ====================

        /// <summary>
        /// 以固定构图锚点缩放（自由镜头下为屏幕中心），不锚定鼠标点。
        /// 滚轮只写目标距离（可多格连滚叠加），实际距离逐帧平滑逼近。
        /// </summary>
        public void Zoom(float stepPower)
        {
            _targetDistance = Mathf.Clamp(_targetDistance * stepPower, _minDistance, MaxDistance);
        }

        /// <summary>
        /// 视线回到棋盘中心（未来"回到棋盘"按钮/探针用；distance&lt;=0 用当前距离）。直接落位不走缓动。
        /// </summary>
        public void FocusBoardCenter(float distance = 0f)
        {
            _focus = Vector3.zero;
            _aimOffset = Vector3.zero;
            if (distance > 0f) _distance = Mathf.Clamp(distance, _minDistance, MaxDistance);
            _targetDistance = _distance;
            ApplyTransform();
        }

        /// <summary>绑定所选立牌及当前技能预览点。预览点清空后恢复常规跟随构图。</summary>
        internal void SetFramingTarget(UnitView unit, Vector3? aimWorld = null)
        {
            if (_followUnit != unit)
            {
                _aimOffset = Vector3.zero;
                _grabPoint = null;
            }
            _followUnit = unit;
            _aimWorld = aimWorld;
        }

        /// <summary>世界点→屏幕位（HUD 拖动圆盘指向锁定用；z≤0=相机背后=不可投影返回 false）</summary>
        public bool TryProjectToScreen(Vector3 worldPos, out Vector2 screenPos)
        {
            screenPos = default;
            if (_camera == null) return false;
            var s = _camera.WorldToScreenPoint(worldPos);
            if (s.z <= 0f) return false;
            screenPos = new Vector2(s.x, s.y);
            return true;
        }

        // ==================== 内部 ====================

        /// <summary>相机位姿 = 注视点 + 视轴距离（俯角固定，旋转永不被交互改变）</summary>
        private void ApplyTransform()
        {
            if (_camera == null) return;
            var rotation = Quaternion.Euler(_pitchDegrees, 0f, 0f);
            Vector3 forward = rotation * Vector3.forward; // (0, -sinθ, cosθ) 朝下前方
            transform.SetPositionAndRotation(_focus - forward * _distance, rotation);
        }

        private Vector3 ClampManualFocus(Vector3 focus)
        {
            float x = Mathf.Max(_focusBounds, _boardHalfSize.x + 2f), z = Mathf.Max(_focusBounds, _boardHalfSize.y + 2f);
            focus.x = Mathf.Clamp(focus.x, -x, x);
            focus.z = Mathf.Clamp(focus.z, -z, z);
            return focus;
        }

        internal void FrameBoard(int width, int height)
        {
            var size = new Vector2(width * 0.5f, height * 0.5f);
            if (_camera == null || _boardHalfSize == size) return;
            _boardHalfSize = size;
            float enlarged = Mathf.Max(1f, Mathf.Max(width, height) / 15f);
            _initialDistance = _distance = _targetDistance = Mathf.Clamp(_sceneDistance * enlarged, _minDistance, MaxDistance);
            _focus = ClampManualFocus(_focus);
            ApplyTransform();
        }

        /// <summary>屏幕点射线与 y=planeHeight 水平面的交点（板面拾取视差修正用；false=射线不与平面相交）</summary>
        public bool TryGetPlanePoint(Vector3 screenPos, float planeHeight, out Vector3 point)
        {
            point = default;
            if (!TryGetScreenRay(screenPos, out var ray)) return false;
            var plane = new Plane(Vector3.up, Vector3.up * planeHeight);
            if (!plane.Raycast(ray, out float enter) || enter <= 0f) return false;
            point = ray.GetPoint(enter);
            return true;
        }

        internal bool TryGetScreenRay(Vector3 screenPos, out Ray ray)
        {
            ray = _camera != null ? _camera.ScreenPointToRay(screenPos) : default;
            return _camera != null;
        }

        /// <summary>屏幕点射线与棋盘平面（y=0，地块底面）的交点（相机平移抓取沿用，B6）。
        /// 点击取格勿用本方法——y=0 交点在俯角下沿视线向远端漂 h/tan(俯角)≈0.2~0.6 格，
        /// 而玩家视觉点击面是地块顶面（docs/14 §86）；取格走 BattleHud.TryPickBoardCell 视差修正版。</summary>
        public bool TryGetBoardPoint(Vector3 screenPos, out Vector3 point)
        {
            return TryGetPlanePoint(screenPos, 0f, out point);
        }

        // （IsPointerOverUI 已删——UI 命中收编为 GestureHub 门2 唯一实现，docs/24 §1.1-2）
    }
}
