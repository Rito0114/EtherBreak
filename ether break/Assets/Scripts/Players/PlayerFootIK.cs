using UnityEngine;

namespace EtherBreak.Players
{
    /// <summary>
    /// 발 IK (Unity 기본 Humanoid IK). 경사·울퉁불퉁한 땅에서 발이 뜨거나 파묻히지 않게
    /// 각 발을 실제 땅 높이에 맞추고, 낮은 쪽 발이 닿도록 골반(몸 전체)을 내린다.
    ///
    /// - 화면에 보이는 것만 고친다. 위치·충돌·공격 판정과 네트워크에는 영향이 없다.
    /// - Animator가 있는 오브젝트(Model)에 붙이고, Animator Controller의 Base Layer에서 IK Pass를 켜야 동작한다.
    /// - 평지에서 발이 땅에 맞게 놓여 있다는 전제로, "평지였다면 땅이 있었을 높이"와 비교해
    ///   각 발 아래 실제 땅이 얼마나 높거나 낮은지만큼 발을 옮긴다. 그래서 걸을 때 발을 드는 동작은 그대로 남는다.
    /// - 경사에서는 CharacterController 캡슐 바닥이 둥글어 몸이 뜨는데, 그 높이도 계산해서 같이 내린다.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    [DisallowMultipleComponent]
    public sealed class PlayerFootIK : MonoBehaviour
    {
        const int BaseLayer = 0;
        const int FramesBeforeWarning = 30;

        [Tooltip("땅으로 칠 레이어. 플레이어 자신의 콜라이더는 자동으로 제외된다")]
        [SerializeField] LayerMask _groundLayers = ~0;

        [Tooltip("IK 세기 (0 = 끔, 1 = 땅에 완전히 맞춤)")]
        [SerializeField, Range(0f, 1f)] float _weight = 1f;

        [Tooltip("발바닥을 땅 기울기에 맞춰 기울일지")]
        [SerializeField] bool _alignFeetToGround = true;

        [Tooltip("발 위 몇 m에서부터 아래로 땅을 찾을지")]
        [SerializeField, Min(0.1f)] float _rayStartHeight = 1f;

        [Tooltip("발 아래로 몇 m까지 땅을 찾을지")]
        [SerializeField, Min(0.1f)] float _rayDepth = 1.5f;

        [Tooltip("발을 위아래로 옮길 수 있는 최대 거리 (m)")]
        [SerializeField, Min(0f)] float _maxFootOffset = 0.8f;

        [Tooltip("골반(몸 전체)을 내릴 수 있는 최대 거리 (m)")]
        [SerializeField, Min(0f)] float _maxPelvisDrop = 0.8f;

        [Tooltip("높이 변화를 따라가는 빠르기. 클수록 바로 따라가고, 작을수록 부드럽다")]
        [SerializeField, Min(0.1f)] float _smoothing = 15f;

        readonly RaycastHit[] _hits = new RaycastHit[8];

        Animator _animator;
        CharacterController _controller;
        Transform _ownerRoot;

        float _currentWeight;
        float _leftOffset;
        float _rightOffset;
        float _pelvisOffset;
        Vector3 _leftNormal = Vector3.up;
        Vector3 _rightNormal = Vector3.up;

        int _framesWithoutIK;
        bool _warnedNoIKPass;

        void Awake()
        {
            _animator = GetComponent<Animator>();
            _controller = GetComponentInParent<CharacterController>();
            _ownerRoot = _controller != null ? _controller.transform : transform;
        }

        void LateUpdate()
        {
            // OnAnimatorIK가 계속 안 불리면 IK Pass가 꺼져 있는 것
            if (_warnedNoIKPass || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null)
                return;

            if (++_framesWithoutIK >= FramesBeforeWarning)
            {
                _warnedNoIKPass = true;
                Debug.LogWarning("[PlayerFootIK] OnAnimatorIK가 호출되지 않아요. Animator Controller의 " +
                                 "Base Layer 설정(톱니바퀴)에서 IK Pass를 켜 주세요.", this);
            }
        }

        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != BaseLayer || !isActiveAndEnabled)
                return;

            _framesWithoutIK = 0;
            float blend = 1f - Mathf.Exp(-_smoothing * Time.deltaTime);

            // 공중에 있으면 IK를 서서히 끈다
            bool grounded = _controller == null || _controller.isGrounded;
            _currentWeight = Mathf.Lerp(_currentWeight, grounded ? _weight : 0f, blend);

            // 애니메이션이 만든 발 위치·회전 (IK를 적용하기 전)
            Vector3 leftFoot = _animator.GetIKPosition(AvatarIKGoal.LeftFoot);
            Vector3 rightFoot = _animator.GetIKPosition(AvatarIKGoal.RightFoot);
            Quaternion leftRotation = _animator.GetIKRotation(AvatarIKGoal.LeftFoot);
            Quaternion rightRotation = _animator.GetIKRotation(AvatarIKGoal.RightFoot);

            float leftTarget = 0f, rightTarget = 0f;
            Vector3 leftNormalTarget = Vector3.up, rightNormalTarget = Vector3.up;

            if (TryFindGround(transform.position, out RaycastHit center))
            {
                // 평지였다면 땅이 있었을 높이 = 몸 아래 땅 + 경사 때문에 캡슐이 뜬 높이
                float flatGroundY = center.point.y + CapsuleSlopeLift(center.normal);

                if (TryFindGround(leftFoot, out RaycastHit leftHit))
                {
                    leftTarget = Mathf.Clamp(leftHit.point.y - flatGroundY, -_maxFootOffset, _maxFootOffset);
                    leftNormalTarget = leftHit.normal;
                }

                if (TryFindGround(rightFoot, out RaycastHit rightHit))
                {
                    rightTarget = Mathf.Clamp(rightHit.point.y - flatGroundY, -_maxFootOffset, _maxFootOffset);
                    rightNormalTarget = rightHit.normal;
                }
            }

            // 낮은 쪽 발이 닿도록 골반을 내린다 (올리지는 않는다: 다리가 펴져 버린다)
            float pelvisTarget = Mathf.Clamp(Mathf.Min(leftTarget, rightTarget), -_maxPelvisDrop, 0f);

            _leftOffset = Mathf.Lerp(_leftOffset, leftTarget, blend);
            _rightOffset = Mathf.Lerp(_rightOffset, rightTarget, blend);
            _pelvisOffset = Mathf.Lerp(_pelvisOffset, pelvisTarget, blend);
            _leftNormal = Vector3.Slerp(_leftNormal, leftNormalTarget, blend);
            _rightNormal = Vector3.Slerp(_rightNormal, rightNormalTarget, blend);

            float weight = _currentWeight;
            _animator.bodyPosition += Vector3.up * (_pelvisOffset * weight);
            ApplyFoot(AvatarIKGoal.LeftFoot, leftFoot, leftRotation, _leftOffset, _leftNormal, weight);
            ApplyFoot(AvatarIKGoal.RightFoot, rightFoot, rightRotation, _rightOffset, _rightNormal, weight);
        }

        void ApplyFoot(AvatarIKGoal goal, Vector3 animatedPosition, Quaternion animatedRotation,
                       float offset, Vector3 groundNormal, float weight)
        {
            _animator.SetIKPositionWeight(goal, weight);
            _animator.SetIKPosition(goal, animatedPosition + Vector3.up * offset);

            if (_alignFeetToGround)
            {
                _animator.SetIKRotationWeight(goal, weight);
                _animator.SetIKRotation(goal, Quaternion.FromToRotation(Vector3.up, groundNormal) * animatedRotation);
            }
            else
            {
                _animator.SetIKRotationWeight(goal, 0f);
            }
        }

        /// <summary>
        /// 경사에서 캡슐이 평지보다 얼마나 떠 있는지 (m).
        /// 캡슐 바닥(반구)이 경사면에 닿으면 몸 중심 아래 땅과 캡슐 사이가 반지름 × (1/cos(경사) - 1) 만큼 벌어진다.
        /// </summary>
        float CapsuleSlopeLift(Vector3 groundNormal)
        {
            if (_controller == null)
                return 0f;

            float cos = Mathf.Clamp(groundNormal.y, 0.2f, 1f);
            Vector3 scale = _controller.transform.lossyScale;
            float radius = _controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) + _controller.skinWidth;
            return radius * (1f / cos - 1f);
        }

        /// <summary>point 바로 위에서 아래로 땅을 찾는다. 플레이어 자신의 콜라이더는 건너뛴다.</summary>
        bool TryFindGround(Vector3 point, out RaycastHit ground)
        {
            var origin = new Vector3(point.x, point.y + _rayStartHeight, point.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, _rayStartHeight + _rayDepth,
                                                _groundLayers, QueryTriggerInteraction.Ignore);

            ground = default;
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.collider.transform.IsChildOf(_ownerRoot) || hit.distance >= nearest)
                    continue;

                nearest = hit.distance;
                ground = hit;
            }
            return nearest < float.MaxValue;
        }
    }
}
