using System.Collections.Generic;
using ZBD.Sim;

namespace ZBD.Core
{
    /// <summary>오프라인 catch-up 동안 이벤트를 모아 "부재중 리포트" 문자열로 요약.</summary>
    public sealed class AwayReport : ISimLogger
    {
        int _nightsSurvived;
        int _breachPenalties;
        int _foodDepletedTicks;
        int _daysAdvanced;

        public void Log(in SimEvent e)
        {
            switch (e.Type)
            {
                case SimEventType.DawnSurvived: _nightsSurvived++; break;
                case SimEventType.OfflineBreachPenalty: _breachPenalties++; break;
                case SimEventType.FoodDepleted: _foodDepletedTicks++; break;
                case SimEventType.DayStarted: _daysAdvanced++; break;
            }
        }

        public IReadOnlyList<string> BuildLines(long elapsedSeconds)
        {
            var lines = new List<string>
            {
                $"부재 시간: {elapsedSeconds / 3600}시간 {elapsedSeconds % 3600 / 60}분"
            };
            if (_nightsSurvived > 0) lines.Add($"밤 {_nightsSurvived}회 생존");
            if (_breachPenalties > 0) lines.Add($"벽 붕괴 {_breachPenalties}회 — 자원을 크게 잃었습니다!");
            if (_foodDepletedTicks > 0) lines.Add("식량이 바닥나 생존자들이 굶주렸습니다");
            if (_daysAdvanced > 0) lines.Add($"{_daysAdvanced}일 경과");
            return lines;
        }
    }
}
