using UnityEngine;

namespace EtherBreak.Players
{
    /// <summary>
    /// 이동 속도를 Animator의 Speed 파라미터로 넘겨 Idle/Walk/Run 블렌드를 고른다.
    /// 애니메이션 상태는 네트워크로 보내지 않고, 로컬·원격 플레이어 모두 속도에서 직접 만든다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAnimationDriver : MonoBehaviour
    {
        public const string SpeedParameter = "Speed";
        static readonly int SpeedId = Animator.StringToHash(SpeedParameter);

        [SerializeField] Animator _animator;

        [Tooltip("속도 값이 바뀔 때 부드럽게 따라가는 시간 (초)")]
        [SerializeField, Min(0f)] float _speedDampTime = 0.1f;

        void Awake()
        {
            if (_animator == null)
                _animator = GetComponentInChildren<Animator>();
        }

        /// <param name="metersPerSecond">수평 이동 속도 (m/s). 블렌드 트리 임계값도 m/s 단위.</param>
        public void SetPlanarSpeed(float metersPerSecond)
        {
            if (_animator != null)
                _animator.SetFloat(SpeedId, metersPerSecond, _speedDampTime, Time.deltaTime);
        }
    }
}
