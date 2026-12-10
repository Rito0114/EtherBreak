namespace EtherBreak.Network
{
    /// <summary>
    /// 로컬 플레이어가 매 틱 만든 입력과 예측 결과를 받는 쪽.
    /// IOCP 클라이언트 소켓 계층이 이걸 구현해서 패킷으로 보내면 된다.
    /// 연결되지 않은 동안(오프라인)에는 아무도 받지 않고 로컬에서만 움직인다.
    /// </summary>
    public interface IPlayerCommandSink
    {
        /// <param name="command">이번 틱 입력 (서버 권위 방식이면 이것을 보낸다)</param>
        /// <param name="predicted">이 입력으로 로컬에서 예측한 결과 (검증용으로 같이 보낼 수 있다)</param>
        void OnLocalTick(in PlayerInputCommand command, in PlayerState predicted);
    }
}
