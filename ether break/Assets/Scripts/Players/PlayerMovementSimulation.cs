using EtherBreak.Network;
using UnityEngine;

namespace EtherBreak.Players
{
    /// <summary>
    /// 한 틱의 이동 규칙. Unity 오브젝트에 의존하지 않는 순수 계산이라
    /// IOCP 서버(C++)에 같은 식으로 옮겨 서버 검증·서버 시뮬레이션에 그대로 쓸 수 있다.
    /// 충돌(지형, 벽)은 여기서 처리하지 않고, 반환한 이동량을 호출한 쪽이 적용한다.
    /// </summary>
    public static class PlayerMovementSimulation
    {
        const float InputDeadZoneSqr = 0.0001f;

        /// <summary>
        /// 입력 하나를 적용해 state의 속도와 방향을 갱신하고, 이번 틱 이동량(m)을 돌려준다.
        /// </summary>
        /// <param name="grounded">직전 이동 후 땅에 닿아 있었는지 (클라: CharacterController, 서버: 높이맵 등)</param>
        public static Vector3 Step(ref PlayerState state, in PlayerInputCommand command,
                                   PlayerMovementSettings settings, float deltaTime, bool grounded)
        {
            // 공격 중에는 제자리에 멈추고 이동 입력으로 돌지도 않는다
            // (공격 중 회전은 PlayerCombatSimulation이 다음 타 시작 직후에만 제한적으로 허용)
            bool attacking = state.IsAttacking;
            Vector2 input = attacking ? Vector2.zero : command.Move;
            if (input.sqrMagnitude > 1f)
                input.Normalize();

            // 수평 속도: 목표 속도를 향해 가속/감속
            bool hasInput = input.sqrMagnitude > InputDeadZoneSqr;
            float maxSpeed = command.Sprint ? settings.RunSpeed : settings.WalkSpeed;
            Vector2 targetVelocity = hasInput ? input.normalized * (maxSpeed * input.magnitude) : Vector2.zero;

            var planarVelocity = new Vector2(state.VelX, state.VelZ);
            if (attacking)
            {
                planarVelocity = Vector2.zero;
            }
            else
            {
                float rate = targetVelocity.sqrMagnitude > planarVelocity.sqrMagnitude
                    ? settings.Acceleration
                    : settings.Deceleration;
                planarVelocity = Vector2.MoveTowards(planarVelocity, targetVelocity, rate * deltaTime);
            }

            // 바라보는 방향: 입력 방향으로 일정 속도로 회전 (앞만 보는 Walk/Run 애니메이션에 맞춤)
            if (hasInput)
            {
                float targetYaw = Mathf.Atan2(input.x, input.y) * Mathf.Rad2Deg;
                state.Yaw = Mathf.Repeat(Mathf.MoveTowardsAngle(state.Yaw, targetYaw, settings.TurnSpeed * deltaTime), 360f);
            }

            // 수직 속도: 땅이면 바닥에 붙이고, 공중이면 중력
            float verticalVelocity = grounded
                ? settings.GroundStickVelocity
                : Mathf.Max(state.VelY + settings.Gravity * deltaTime, settings.MaxFallSpeed);

            state.VelX = planarVelocity.x;
            state.VelY = verticalVelocity;
            state.VelZ = planarVelocity.y;
            state.Tick = command.Tick;

            return new Vector3(planarVelocity.x, verticalVelocity, planarVelocity.y) * deltaTime;
        }
    }
}
