using System.Collections.Generic;
using ZBD.Sim;

namespace ZBD.Core
{
    /// <summary>오프라인 catch-up 동안 이벤트를 모아 "부재중 리포트" 문자열로 요약.</summary>
    public sealed class AwayReport : ISimLogger
    {
        int _wavesCleared;
        bool _sessionEnded;
        int _endedWave;
        int _macroExecutions;
        int _macroFailures;
        BigNumber _goldEarned;
        int _redCoinsEarned;

        public void Log(in SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.WaveCleared: _wavesCleared++; break;
                case SimEventType.SessionEnded:
                    _sessionEnded = true;
                    _endedWave = e.Value;
                    break;
                case SimEventType.MacroExecuted: _macroExecutions++; break;
                case SimEventType.MacroFailed: _macroFailures++; break;
                case SimEventType.GoldEarned: _goldEarned += e.Amount; break;
                case SimEventType.RedCoinsEarned: _redCoinsEarned += e.Value; break;
            }
        }

        public IReadOnlyList<string> BuildLines(long elapsedSeconds)
        {
            var lines = new List<string>
            {
                $"진행 시간: {elapsedSeconds / 3600}시간 {elapsedSeconds % 3600 / 60}분 {elapsedSeconds % 60}초",
                _macroFailures > 0
                    ? $"자동 실행: {_macroExecutions}회 (고철 부족 실패 {_macroFailures}회)"
                    : $"자동 실행: {_macroExecutions}회"
            };
            if (_wavesCleared > 0) lines.Add($"웨이브 {_wavesCleared}개 돌파");
            if (_sessionEnded) lines.Add($"웨이브 {_endedWave}에서 벽 붕괴 — 세션 종료");
            if (_goldEarned > 0)
            {
                lines.Add(_redCoinsEarned > 0
                    ? $"골드 +{NumberFormat.Compact(_goldEarned)} · 레드코인 +{_redCoinsEarned} 획득 (강화 초기화됨)"
                    : $"골드 +{NumberFormat.Compact(_goldEarned)} 획득 (강화 초기화됨)");
            }
            return lines;
        }
    }
}
