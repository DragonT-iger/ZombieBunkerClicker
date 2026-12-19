using System;

namespace ZBD.Sim
{
    /// <summary>
    /// 결정론적 틱에서 갱신되는 좀비 한 개체의 상태.
    /// 위치는 중앙으로 향하는 직선 경로이므로 각도와 반지름만 정수 밀리유닛으로 저장한다.
    /// </summary>
    [Serializable]
    public struct ZombieState
    {
        public int Id;
        public BigNumber Hp, SpawnHp;
        public int AngleMilliDegrees;
        public int RadiusMilli;
        public int StopRadiusMilli;
        public int AttackCooldownTicks;
        public bool IsBoss;

        public bool ReachedWall => RadiusMilli <= StopRadiusMilli;
        public float AngleDegrees => AngleMilliDegrees / 1000f;
        public float Radius => RadiusMilli / 1000f;
        public float StopRadius => StopRadiusMilli / 1000f;
    }
}
