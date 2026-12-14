using System;
using EtherBreak.Network;
using UnityEngine;

namespace EtherBreak.Players
{
    /// <summary>
    /// 내가 조작하는 플레이어.
    /// 1) 고정 틱(NetConfig.TickRate)마다 입력을 PlayerInputCommand로 만들고
    /// 2) 서버와 같은 규칙(PlayerCombatSimulation → PlayerMovementSimulation)으로 미리 움직여 본 뒤(예측)
    /// 3) 입력과 결과를 기록해 두고 네트워크 계층(IPlayerCommandSink)에 넘긴다.
    /// 서버 상태가 오면 ApplyServerState로 예측을 맞춘다. 화면에는 틱 사이를 보간해서 그린다.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DisallowMultipleComponent]
    public sealed class LocalPlayerController : MonoBehaviour
    {
        /// <summary>입력·예측 기록 개수 (30Hz 기준 약 2초). 서버 왕복 지연보다 길어야 한다.</summary>
        const int HistorySize = 64;

        [SerializeField] PlayerMovementSettings _settings = new PlayerMovementSettings();

        [SerializeField] PlayerCombatSettings _combat = new PlayerCombatSettings();

        [Tooltip("틱 사이를 보간해서 그릴 모델 (자식 오브젝트)")]
        [SerializeField] Transform _visual;

        [SerializeField] PlayerAnimationDriver _animationDriver;

        [Tooltip("이동 방향의 기준이 되는 카메라. 비우면 Main Camera")]
        [SerializeField] Transform _cameraTransform;

        [Tooltip("서버 상태와 이 거리(m)보다 더 차이 나면 서버 쪽으로 보정")]
        [SerializeField, Min(0f)] float _reconcileTolerance = 0.05f;

        readonly PlayerInputCommand[] _commandHistory = new PlayerInputCommand[HistorySize];
        readonly PlayerState[] _stateHistory = new PlayerState[HistorySize];

        CharacterController _controller;
        PlayerInputReader _input;
        IPlayerCommandSink _sink;
        Vector3 _visualLocalPosition;
        Quaternion _visualLocalRotation = Quaternion.identity;
        PlayerState _previous;
        PlayerState _current;
        uint _tick;
        float _accumulator;
        bool _attackPressed;

        public PlayerMovementSettings Settings => _settings;
        public PlayerCombatSettings Combat => _combat;
        public PlayerState CurrentState => _current;
        public uint CurrentTick => _tick;

        /// <summary>서버에 연결되면 소켓 계층을 넣고, 끊기면 null을 넣는다.</summary>
        public void SetCommandSink(IPlayerCommandSink sink) => _sink = sink;

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (_animationDriver == null)
                _animationDriver = GetComponent<PlayerAnimationDriver>();
            if (_visual != null)
            {
                _visualLocalPosition = _visual.localPosition;
                _visualLocalRotation = _visual.localRotation;
            }

            _current = new PlayerState { Position = transform.position, Yaw = transform.eulerAngles.y };
            _previous = _current;
            _input = new PlayerInputReader();
        }

        void Update()
        {
            // 클릭은 한 틱(33ms)보다 짧을 수 있어, 눌린 것을 기억해 두었다가 다음 틱에 넣는다
            if (_input.AttackPressedThisFrame)
                _attackPressed = true;

            _accumulator += Time.deltaTime;

            int steps = 0;
            while (_accumulator >= NetConfig.TickDelta && steps < NetConfig.MaxTicksPerFrame)
            {
                _accumulator -= NetConfig.TickDelta;
                RunTick();
                steps++;
            }

            // 너무 밀렸으면 남은 틱은 버린다 (따라잡느라 계속 느려지는 것 방지)
            if (_accumulator >= NetConfig.TickDelta)
                _accumulator %= NetConfig.TickDelta;

            UpdateVisual(_accumulator / NetConfig.TickDelta);
        }

        void RunTick()
        {
            _tick++;
            PlayerInputCommand command = SampleCommand(_tick);

            _previous = _current;
            _current = Simulate(_current, command);

            int slot = Slot(_tick);
            _commandHistory[slot] = command;
            _stateHistory[slot] = _current;

            _sink?.OnLocalTick(command, _current);
        }

        /// <summary>화면 기준 입력을 카메라 방향으로 돌려 월드 방향 입력으로 만든다.</summary>
        PlayerInputCommand SampleCommand(uint tick)
        {
            Vector2 raw = _input.Move;

            Transform cameraTransform = _cameraTransform;
            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;
            float cameraYaw = cameraTransform != null ? cameraTransform.eulerAngles.y : 0f;

            Vector3 world = Quaternion.Euler(0f, cameraYaw, 0f) * new Vector3(raw.x, 0f, raw.y);

            byte buttons = 0;
            if (_input.Sprint)
                buttons |= PlayerInputCommand.ButtonSprint;
            if (_attackPressed)
                buttons |= PlayerInputCommand.ButtonAttack;
            _attackPressed = false; // 한 번 누른 공격은 한 틱에만 넣는다

            return new PlayerInputCommand
            {
                Tick = tick,
                MoveX = world.x,
                MoveZ = world.z,
                Buttons = buttons,
            };
        }

        /// <summary>입력 하나를 적용하고 충돌(지형·벽)은 CharacterController로 처리한다.</summary>
        PlayerState Simulate(PlayerState state, in PlayerInputCommand command)
        {
            PlayerCombatSimulation.Step(ref state, command, _combat);
            Vector3 delta = PlayerMovementSimulation.Step(ref state, command, _settings,
                                                          NetConfig.TickDelta, _controller.isGrounded);
            _controller.Move(delta);
            state.Position = transform.position;
            transform.rotation = state.Rotation;
            return state;
        }

        void UpdateVisual(float alpha)
        {
            if (_visual != null)
            {
                Vector3 position = Vector3.Lerp(_previous.Position, _current.Position, alpha);
                Quaternion rotation = Quaternion.Euler(0f, Mathf.LerpAngle(_previous.Yaw, _current.Yaw, alpha), 0f);
                _visual.SetPositionAndRotation(position + rotation * _visualLocalPosition,
                                               rotation * _visualLocalRotation);
            }

            if (_animationDriver != null)
            {
                _animationDriver.SetPlanarSpeed(Mathf.Lerp(_previous.PlanarSpeed, _current.PlanarSpeed, alpha));
                _animationDriver.SetCombo(_current.ComboStep, _current.ComboTick);
            }
        }

        /// <summary>
        /// 서버가 확정한 내 상태를 받았을 때 호출한다 (수신 스레드가 아니라 메인 스레드에서).
        /// serverState.Tick은 "서버가 마지막으로 처리한 이 클라이언트의 입력 틱"이어야 한다.
        /// 예측과 어긋났으면 서버 상태로 되돌린 뒤 아직 서버가 처리하지 않은 입력을 다시 적용한다.
        /// </summary>
        public void ApplyServerState(in PlayerState serverState)
        {
            bool inHistory = serverState.Tick <= _tick && _tick - serverState.Tick < HistorySize;
            if (!inHistory)
            {
                Teleport(serverState);
                return;
            }

            int slot = Slot(serverState.Tick);
            PlayerState predicted = _stateHistory[slot];
            float tolerance = _reconcileTolerance * _reconcileTolerance;
            if (predicted.Tick == serverState.Tick &&
                (predicted.Position - serverState.Position).sqrMagnitude <= tolerance &&
                predicted.ComboStep == serverState.ComboStep &&
                predicted.ComboTick == serverState.ComboTick)
                return; // 예측이 맞았다

            PlayerState state = serverState;
            SetControllerPosition(state.Position);
            _stateHistory[slot] = state;

            for (uint t = serverState.Tick + 1; t <= _tick; t++)
            {
                int s = Slot(t);
                state = Simulate(state, _commandHistory[s]);
                _stateHistory[s] = state;
            }

            _current = state; // _previous는 그대로 두어 한 틱 동안 부드럽게 따라가게 한다
        }

        /// <summary>스폰·순간이동처럼 서버가 위치를 바로 정할 때. 예측 기록도 비운다.</summary>
        public void Teleport(in PlayerState state)
        {
            SetControllerPosition(state.Position);
            transform.rotation = state.Rotation;
            _current = state;
            _previous = state;
            Array.Clear(_stateHistory, 0, _stateHistory.Length);
        }

        void SetControllerPosition(Vector3 position)
        {
            // 켜진 CharacterController는 transform을 직접 옮겨도 무시될 수 있어 잠깐 끈다
            _controller.enabled = false;
            transform.position = position;
            _controller.enabled = true;
        }

        static int Slot(uint tick) => (int)(tick % HistorySize);
    }
}
