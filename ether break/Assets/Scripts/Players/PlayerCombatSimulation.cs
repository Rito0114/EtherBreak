using EtherBreak.Network;
using UnityEngine;

namespace EtherBreak.Players
{
    /// <summary>
    /// 한 틱의 연속 공격 규칙. 이동 규칙처럼 Unity에 의존하지 않아 서버(C++)에 그대로 옮길 수 있다.
    /// - 공격 중이 아닐 때 공격 입력 → 1타 시작. 1타는 바라보던 방향 그대로 공격한다.
    /// - 2타부터는 그 타가 시작된 직후(FollowUpTurnTime) 동안만 방향키 쪽으로
    ///   최대 FollowUpTurnAngle까지 부드럽게 돌 수 있다. 그 외 공격 중에는 돌지 않는다.
    /// - 타 도중 입력 창(InputWindowStart ~ 타 끝)에 다시 누르면 → 연결 시점(ChainStart)에 다음 타로 이어진다.
    ///   연결 시점이 이미 지났으면 누른 즉시 이어진다. (회수 동작을 건너뛰어 타 사이 간격이 줄어든다)
    /// - 입력 창 안에 누르지 않으면 → 그 타가 끝까지(Duration) 재생된 뒤 콤보가 끊기고 다시 움직일 수 있다.
    /// - 마지막 타가 끝나면 콤보가 끝난다. 다음 공격은 다시 1타부터.
    /// 이동보다 먼저 호출해야 한다 (공격 중이면 PlayerMovementSimulation이 이동·회전을 막는다).
    /// </summary>
    public static class PlayerCombatSimulation
    {
        const float InputDeadZoneSqr = 0.0001f;

        public static void Step(ref PlayerState state, in PlayerInputCommand command, PlayerCombatSettings settings)
        {
            ComboHit[] hits = settings.Hits;
            if (hits == null || hits.Length == 0 || state.ComboStep > hits.Length)
            {
                EndCombo(ref state);
                return;
            }

            if (!state.IsAttacking)
            {
                if (command.Attack)
                    StartHit(ref state, 1);
                return;
            }

            ComboHit hit = hits[state.ComboStep - 1];
            if (state.ComboTick < ushort.MaxValue)
                state.ComboTick++;

            // 입력 창 안에서 누르면 다음 타 예약 (마지막 타에서는 이어질 타가 없다)
            bool hasNextHit = state.ComboStep < hits.Length;
            if (command.Attack && hasNextHit && state.ComboTick >= hit.InputWindowStartTicks)
                state.ComboQueued = 1;

            if (state.ComboQueued != 0 && state.ComboTick >= hit.ChainStartTicks)
                StartHit(ref state, state.ComboStep + 1); // 다음 타 예약됨 → 연결 시점에 바로 넘어간다
            else if (state.ComboTick >= hit.DurationTicks)
                EndCombo(ref state); // 중간에 멈췄으면 회수 동작까지 끝난 뒤 여기서 끊긴다

            ApplyFollowUpTurn(ref state, command, settings);
        }

        /// <summary>2타부터, 타가 시작된 직후에만 방향키 쪽으로 제한된 각도만큼 돈다.</summary>
        static void ApplyFollowUpTurn(ref PlayerState state, in PlayerInputCommand command, PlayerCombatSettings settings)
        {
            if (state.ComboStep < 2 || state.ComboTick >= settings.FollowUpTurnTicks)
                return;

            Vector2 input = command.Move;
            if (input.sqrMagnitude <= InputDeadZoneSqr)
                return; // 방향키를 안 누르면 이전 타 방향 그대로

            float targetYaw = Mathf.Atan2(input.x, input.y) * Mathf.Rad2Deg;
            state.Yaw = Mathf.Repeat(Mathf.MoveTowardsAngle(state.Yaw, targetYaw, settings.FollowUpTurnPerTick), 360f);
        }

        static void StartHit(ref PlayerState state, int step)
        {
            state.ComboStep = (byte)step;
            state.ComboTick = 0;
            state.ComboQueued = 0;
        }

        static void EndCombo(ref PlayerState state)
        {
            state.ComboStep = 0;
            state.ComboTick = 0;
            state.ComboQueued = 0;
        }
    }
}
