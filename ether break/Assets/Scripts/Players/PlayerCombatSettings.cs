using System;
using EtherBreak.Network;
using UnityEngine;

namespace EtherBreak.Players
{
    /// <summary>연속 공격 한 타의 타이밍.</summary>
    [Serializable]
    public sealed class ComboHit
    {
        [Tooltip("이 타의 길이 (초). 공격 애니메이션을 넣으면 클립 길이에 맞춘다. " +
                 "다음 타를 누르지 않았으면 이 길이를 다 채운 뒤(회수 동작까지) 콤보가 끝난다")]
        [Min(0.05f)] public float Duration = 0.6f;

        [Tooltip("다음 타 입력을 받기 시작하는 시점 (0 = 타 시작, 1 = 타 끝). " +
                 "이 시점부터 타가 끝날 때까지 누르면 다음 타로 이어지고, 안 누르면 콤보가 끊긴다")]
        [Range(0f, 1f)] public float InputWindowStart = 0.3f;

        [Tooltip("다음 타를 눌러 두었을 때 다음 타로 넘어가는 시점 (0 = 타 시작, 1 = 타 끝). " +
                 "보통 휘두르기가 끝나는 지점에 맞춘다. 이 시점이 지난 뒤에 누르면 누른 즉시 넘어간다. " +
                 "1이면 타가 끝까지 재생된 뒤 넘어간다. 마지막 타에서는 쓰이지 않는다")]
        [Range(0f, 1f)] public float ChainStart = 0.6f;

        public ComboHit() { }

        public ComboHit(float duration, float inputWindowStart, float chainStart)
        {
            Duration = duration;
            InputWindowStart = inputWindowStart;
            ChainStart = chainStart;
        }

        /// <summary>타 길이 (틱). 서버도 같은 식으로 계산해야 한다.</summary>
        public int DurationTicks => Mathf.Max(1, Mathf.RoundToInt(Duration * NetConfig.TickRate));

        /// <summary>다음 타 입력을 받기 시작하는 틱.</summary>
        public int InputWindowStartTicks => Mathf.RoundToInt(DurationTicks * InputWindowStart);

        /// <summary>다음 타가 예약돼 있으면 넘어가는 틱 (타 길이를 넘지 않는다).</summary>
        public int ChainStartTicks => Mathf.Min(DurationTicks, Mathf.RoundToInt(DurationTicks * ChainStart));
    }

    /// <summary>
    /// 연속 공격 수치. 서버도 같은 값으로 판정해야 하므로, 값을 바꾸면 서버 쪽 상수도 같이 맞춘다.
    /// </summary>
    [Serializable]
    public sealed class PlayerCombatSettings
    {
        [Tooltip("연속 공격 각 타 (위에서부터 1타, 2타, 3타)")]
        public ComboHit[] Hits =
        {
            new ComboHit(0.6f, 0.3f, 0.6f),
            new ComboHit(0.6f, 0.3f, 0.6f),
            new ComboHit(0.8f, 0.3f, 0.6f),
        };

        [Tooltip("2타부터, 다음 타가 시작될 때 방향키 쪽으로 몸을 돌릴 수 있는 최대 각도 (도). " +
                 "0이면 1타를 시작한 방향으로 끝까지 고정")]
        [Range(0f, 180f)] public float FollowUpTurnAngle = 60f;

        [Tooltip("다음 타가 시작된 뒤 몸을 돌리는 시간 (초). 이 시간 동안 위 각도까지 부드럽게 돈다")]
        [Min(0.01f)] public float FollowUpTurnTime = 0.15f;

        /// <summary>다음 타 시작 후 회전을 허용하는 틱 수.</summary>
        public int FollowUpTurnTicks => Mathf.Max(1, Mathf.RoundToInt(FollowUpTurnTime * NetConfig.TickRate));

        /// <summary>회전 허용 시간 동안 한 틱에 돌 수 있는 최대 각도 (도). 합치면 FollowUpTurnAngle.</summary>
        public float FollowUpTurnPerTick => FollowUpTurnAngle / FollowUpTurnTicks;
    }
}
