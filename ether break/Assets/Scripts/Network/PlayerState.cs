using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace EtherBreak.Network
{
    /// <summary>
    /// 한 틱이 끝난 시점의 플레이어 상태. 서버가 확정해서 내려주는 "결과" 데이터이며,
    /// 로컬 예측·서버 보정·다른 플레이어 보간이 모두 이 구조체 하나로 움직인다.
    /// 애니메이션은 동기화하지 않고, 이 상태(속도·콤보 단계)에서 각 클라이언트가 직접 만든다.
    ///
    /// C++ 서버 대응 구조체:
    /// <code>
    /// #pragma pack(push, 1)
    /// struct PlayerState {
    ///     uint32_t tick;
    ///     float posX, posY, posZ;
    ///     float velX, velY, velZ;
    ///     float yaw;
    ///     uint8_t comboStep;    // 0 = 공격 안 함, 1~3 = 몇 번째 타
    ///     uint8_t comboQueued;  // 1 = 다음 타 입력이 들어옴
    ///     uint16_t comboTick;   // 현재 타가 시작된 뒤 지난 틱 수
    /// };
    /// #pragma pack(pop)
    /// </code>
    /// </summary>
    [Serializable]
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct PlayerState
    {
        /// <summary>이 상태를 만든 입력의 틱 번호.</summary>
        public uint Tick;

        public float PosX, PosY, PosZ;
        public float VelX, VelY, VelZ;

        /// <summary>캐릭터가 바라보는 방향 (Y축 회전, 도 단위, 0 = +Z).</summary>
        public float Yaw;

        /// <summary>연속 공격 단계. 0 = 공격 안 함, 1부터 = 몇 번째 타.</summary>
        public byte ComboStep;

        /// <summary>현재 타 도중에 다음 타 입력이 들어왔으면 1.</summary>
        public byte ComboQueued;

        /// <summary>현재 타가 시작된 뒤 지난 틱 수.</summary>
        public ushort ComboTick;

        public bool IsAttacking => ComboStep != 0;

        public Vector3 Position
        {
            get => new Vector3(PosX, PosY, PosZ);
            set { PosX = value.x; PosY = value.y; PosZ = value.z; }
        }

        public Vector3 Velocity
        {
            get => new Vector3(VelX, VelY, VelZ);
            set { VelX = value.x; VelY = value.y; VelZ = value.z; }
        }

        /// <summary>수평 이동 속도(m/s). 애니메이션 블렌드에 쓴다.</summary>
        public float PlanarSpeed => Mathf.Sqrt(VelX * VelX + VelZ * VelZ);

        public Quaternion Rotation => Quaternion.Euler(0f, Yaw, 0f);
    }
}
