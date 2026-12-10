namespace EtherBreak.Network
{
    /// <summary>
    /// 클라이언트와 IOCP 서버가 반드시 같은 값을 써야 하는 시뮬레이션 상수.
    /// 서버(C++) 쪽에도 같은 값으로 정의해 두어야 예측 결과가 서버와 일치한다.
    /// </summary>
    public static class NetConfig
    {
        /// <summary>초당 시뮬레이션 틱 수. 입력 1개 = 1틱.</summary>
        public const int TickRate = 30;

        /// <summary>1틱의 길이(초).</summary>
        public const float TickDelta = 1f / TickRate;

        /// <summary>프레임이 크게 밀렸을 때 한 프레임에 따라잡을 최대 틱 수.</summary>
        public const int MaxTicksPerFrame = 5;
    }
}
