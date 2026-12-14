using UnityEngine;

namespace EtherBreak.Players
{
    /// <summary>
    /// 플레이어 상태를 애니메이션으로 바꾼다.
    /// - 이동: 수평 속도를 Speed(Float) 파라미터로 넘겨 Locomotion 블렌드(Idle/Walk/Run)를 고른다.
    /// - 공격: 콤보 단계가 바뀌면 해당 공격 상태를 CrossFade로 직접 재생하고, 콤보가 끝나면 Locomotion으로 돌아간다.
    ///   그래서 Animator Controller에는 공격 상태만 만들어 두면 되고, 전이(화살표)나 파라미터는 필요 없다.
    /// 애니메이션 상태는 네트워크로 보내지 않고, 로컬·원격 플레이어 모두 상태에서 직접 만든다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerAnimationDriver : MonoBehaviour
    {
        public const string SpeedParameter = "Speed";
        static readonly int SpeedId = Animator.StringToHash(SpeedParameter);

        const int BaseLayer = 0;

        [SerializeField] Animator _animator;

        [Tooltip("속도 값이 바뀔 때 부드럽게 따라가는 시간 (초)")]
        [SerializeField, Min(0f)] float _speedDampTime = 0.1f;

        [Header("공격 (CrossFade)")]
        [Tooltip("이동 블렌드 트리 상태 이름. 콤보가 끝나면 여기로 돌아온다")]
        [SerializeField] string _locomotionState = "Locomotion";

        [Tooltip("공격 상태 이름 (위에서부터 1타, 2타, 3타). Animator Controller의 상태 이름과 같아야 한다")]
        [SerializeField] string[] _attackStates = { "Attack1", "Attack2", "Attack3" };

        [Tooltip("공격 상태로 넘어갈 때 섞는 시간 (초)")]
        [SerializeField, Min(0f)] float _attackFadeTime = 0.1f;

        [Tooltip("콤보가 끝나고 이동 상태로 돌아갈 때 섞는 시간 (초)")]
        [SerializeField, Min(0f)] float _returnFadeTime = 0.2f;

        int _locomotionHash;
        int[] _attackHashes;
        int _lastComboStep;
        int _lastComboTick;

        void Awake()
        {
            if (_animator == null)
                _animator = GetComponentInChildren<Animator>();

            _locomotionHash = Animator.StringToHash(_locomotionState);
            _attackHashes = new int[_attackStates.Length];
            for (int i = 0; i < _attackStates.Length; i++)
                _attackHashes[i] = Animator.StringToHash(_attackStates[i]);
        }

        /// <param name="metersPerSecond">수평 이동 속도 (m/s). 블렌드 트리 임계값도 m/s 단위.</param>
        public void SetPlanarSpeed(float metersPerSecond)
        {
            if (_animator != null)
                _animator.SetFloat(SpeedId, metersPerSecond, _speedDampTime, Time.deltaTime);
        }

        /// <summary>
        /// 콤보 상태를 넘긴다. 단계가 바뀌었거나, 같은 단계가 처음부터 다시 시작됐으면(콤보가 끊긴 뒤 다시 1타 등)
        /// 해당 상태를 CrossFade로 재생한다. Controller에 그 상태가 없으면 아무것도 하지 않는다.
        /// </summary>
        /// <param name="step">0 = 공격 안 함, 1부터 = 몇 번째 타</param>
        /// <param name="comboTick">현재 타가 시작된 뒤 지난 틱 수</param>
        public void SetCombo(int step, int comboTick)
        {
            if (_animator == null)
                return;

            // 같은 단계인데 틱이 줄었으면 그 타가 새로 시작된 것 (프레임이 느려 0을 못 보고 지나친 경우)
            bool restarted = step != 0 && step == _lastComboStep && comboTick < _lastComboTick;
            bool changed = step != _lastComboStep;
            _lastComboStep = step;
            _lastComboTick = comboTick;
            if (!changed && !restarted)
                return;

            if (step <= 0)
            {
                CrossFadeIfExists(_locomotionHash, _returnFadeTime);
                return;
            }

            int index = step - 1;
            if (index < _attackHashes.Length)
                CrossFadeIfExists(_attackHashes[index], _attackFadeTime);
        }

        void CrossFadeIfExists(int stateHash, float fadeSeconds)
        {
            if (_animator.HasState(BaseLayer, stateHash))
                _animator.CrossFadeInFixedTime(stateHash, fadeSeconds, BaseLayer, 0f);
        }
    }
}
