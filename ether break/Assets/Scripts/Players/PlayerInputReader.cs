using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EtherBreak.Players
{
    /// <summary>
    /// Input System에서 이동 입력을 읽는다. 로컬 플레이어만 가지며,
    /// 다른 플레이어(원격)는 입력 대신 서버 상태로 움직인다.
    /// Project Settings > Input System Package 의 프로젝트 공용 액션(InputSystem_Actions)을 사용한다.
    /// </summary>
    public sealed class PlayerInputReader
    {
        const string MoveActionPath = "Player/Move";
        const string SprintActionPath = "Player/Sprint";

        readonly InputAction _move;
        readonly InputAction _sprint;

        public PlayerInputReader()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
                throw new InvalidOperationException(
                    "프로젝트 공용 Input Actions가 지정되지 않았습니다. " +
                    "Project Settings > Input System Package 에서 InputSystem_Actions 를 지정하세요.");

            _move = actions.FindAction(MoveActionPath, throwIfNotFound: true);
            _sprint = actions.FindAction(SprintActionPath, throwIfNotFound: true);
            _move.Enable();
            _sprint.Enable();
        }

        /// <summary>화면 기준 이동 입력 (x: 좌우, y: 앞뒤).</summary>
        public Vector2 Move => _move.ReadValue<Vector2>();

        public bool Sprint => _sprint.IsPressed();
    }
}
