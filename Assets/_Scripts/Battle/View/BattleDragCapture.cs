namespace GIC.Battle
{
    /// <summary>One gesture owns one pointer until release. Movement and aim each have their own capture.</summary>
    public struct BattleDragCapture
    {
        public int? PointerId { get; private set; }

        public bool TryCapture(int pointerId, BattleDragCapture other)
        {
            if (PointerId.HasValue || other.Owns(pointerId)) return false;
            PointerId = pointerId;
            return true;
        }

        public bool Owns(int pointerId) => PointerId == pointerId;
        public void Clear() => PointerId = null;
    }
}
