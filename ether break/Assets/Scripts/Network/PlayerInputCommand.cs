using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace EtherBreak.Network
{
    /// <summary>
    /// 한 틱 동안의 플레이어 입력. 클라이언트 → 서버로 보내는 "원인" 데이터다.
    /// 카메라 방향은 클라이언트에서 이미 월드 방향으로 바꿔 넣으므로, 서버는 카메라를 몰라도 된다.
    ///
    /// C++ 서버 대응 구조체 (필드 순서·크기 동일):
    /// <code>
    /// #pragma pack(push, 1)
    /// struct PlayerInputCommand { uint32_t tick; float moveX; float moveZ; uint8_t buttons; };
    /// #pragma pack(pop)
    /// </code>
    /// </summary>
    [Serializable]
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct PlayerInputCommand
    {
        public const byte ButtonSprint = 1 << 0;

        /// <summary>이 입력이 적용되는 틱 번호(클라이언트가 1부터 매김).</summary>
        public uint Tick;

        /// <summary>월드 기준 이동 방향 X (-1 ~ 1).</summary>
        public float MoveX;

        /// <summary>월드 기준 이동 방향 Z (-1 ~ 1).</summary>
        public float MoveZ;

        /// <summary>버튼 비트 플래그 (ButtonSprint 등).</summary>
        public byte Buttons;

        public Vector2 Move => new Vector2(MoveX, MoveZ);
        public bool Sprint => (Buttons & ButtonSprint) != 0;
    }
}
