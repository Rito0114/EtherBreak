using System;
using UnityEngine;

namespace EtherBreak.Players
{
    /// <summary>
    /// 이동 수치. 서버도 같은 값으로 시뮬레이션해야 하므로, 값을 바꾸면 서버 쪽 상수도 같이 맞춘다.
    /// </summary>
    [Serializable]
    public sealed class PlayerMovementSettings
    {
        [Tooltip("걷기 속도 (m/s)")]
        [Min(0f)] public float WalkSpeed = 2f;

        [Tooltip("달리기 속도 (m/s), Sprint를 누르고 있을 때")]
        [Min(0f)] public float RunSpeed = 5.5f;

        [Tooltip("목표 속도까지 올라가는 가속도 (m/s²)")]
        [Min(0f)] public float Acceleration = 12f;

        [Tooltip("입력을 놓았을 때 멈추는 감속도 (m/s²)")]
        [Min(0f)] public float Deceleration = 16f;

        [Tooltip("이동 방향으로 몸을 돌리는 속도 (도/초)")]
        [Min(0f)] public float TurnSpeed = 720f;

        [Tooltip("중력 가속도 (m/s², 음수)")]
        public float Gravity = -20f;

        [Tooltip("땅에 붙어 있을 때 아래로 누르는 속도 (경사에서 뜨지 않게)")]
        public float GroundStickVelocity = -2f;

        [Tooltip("최대 낙하 속도 (m/s, 음수)")]
        public float MaxFallSpeed = -50f;
    }
}
