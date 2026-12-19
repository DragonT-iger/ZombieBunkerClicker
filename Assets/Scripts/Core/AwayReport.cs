using System;
using ZBD.Sim;

namespace ZBD.Core
{
    /// <summary>완료된 시뮬레이션에서 화면 재생에 필요한 숫자만 보관한다.</summary>
    public sealed class AwayReport : IOfflineObserver
    {
        public struct Frame
        {
            public int Restarts, BestWave, Tick, Wave, Level, Kills, Executions, Failures, Purchases;
            public float Health;
            public UpgradeKind LastPurchase;
            public int PurchaseTick, WaveTick, LevelTick;
        }

        // 첫 구간에서 방벽이 무너져도 촘촘하게 기록하고 장시간 생존하면 표본 간격을 늘린다.
        const int Intervals = 512;
        readonly Frame[] _frames = new Frame[Intervals + 1];
        int _stride = 1, _count;
        Frame _current;
        public long Seconds { get; }
        public int LimitSeconds { get; }
        public double RewardRate { get; }
        public bool FastForward { get; }
        public BigNumber Gold { get; private set; }
        public int RedCoins { get; private set; }
        public int Ticks => _current.Tick;
        public Frame Start => _frames[0];

        public AwayReport(in BunkerState initial, long seconds, bool fastForward)
        {
            Seconds = seconds;
            LimitSeconds = initial.OfflineSeconds;
            RewardRate = initial.OfflineRewardTenths / 10d;
            FastForward = fastForward;
            _current.Level = initial.BunkerLevel;
            _current.BestWave = _current.Wave = initial.Wave;
            Capture(in initial);
        }

        public void Log(in SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.ZombieKilled: _current.Kills++; break;
                case SimEventType.MacroExecuted: _current.Executions++; break;
                case SimEventType.MacroFailed: _current.Failures++; break;
                case SimEventType.UpgradeBought:
                    _current.Purchases++;
                    _current.LastPurchase = e.Source;
                    _current.PurchaseTick = _current.Tick + 1;
                    break;
                case SimEventType.SessionEnded:
                    _current.Restarts++;
                    _current.PurchaseTick = _current.LevelTick = 0;
                    _current.WaveTick = _current.Tick + 1;
                    break;
                case SimEventType.GoldEarned: Gold += e.Amount; break;
                case SimEventType.RedCoinsEarned: RedCoins += e.Value; break;
            }
        }

        public void AfterTick(in BunkerState state)
        {
            _current.Tick++;
            if (state.Wave != _current.Wave) _current.WaveTick = _current.Tick;
            _current.Wave = state.Wave;
            _current.BestWave = Math.Max(_current.BestWave, state.Wave);
            if (state.BunkerLevel != _current.Level)
            {
                _current.Level = state.BunkerLevel;
                _current.LevelTick = _current.Tick;
            }
            if (_current.Tick % _stride == 0) Capture(in state);
        }

        void Capture(in BunkerState state)
        {
            _current.Health = (float)BigNumber.Ratio(state.WallHp, state.MaxWallHp);
            if (_count == _frames.Length)
            {
                for (int i = 0; i <= Intervals / 2; i++) _frames[i] = _frames[i * 2];
                _count = Intervals / 2 + 1;
                _stride *= 2;
                if (_current.Tick % _stride != 0) return;
            }
            _frames[_count++] = _current;
        }

        public void Finish(in BunkerState state)
        {
            _current.Health = (float)BigNumber.Ratio(state.WallHp, state.MaxWallHp);
        }

        public Frame At(int tick)
        {
            if (tick >= Ticks) return _current;
            return _frames[Math.Max(0, tick) / _stride];
        }
    }
}
