using System;

namespace ZBD.Sim
{
    /// <summary>
    /// 매크로 블록 = UI 버튼 누르기 시도. 조건이 안 되면(고철 부족 등) 조용히 실패하고 넘어간다.
    /// 빈 슬롯 개념은 없다 — 아무것도 배치하지 않은 슬롯은 기본 동작인 수동수집(Tap)을 실행한다.
    /// </summary>
    public enum SimCommandType
    {
        Tap = 0,            // 수동 수집 (화면 탭) — 기본 블록
        BuyAttack = 1,      // 공격 데미지 업그레이드 버튼
        BuyWall = 2,        // 벙커 체력 업그레이드 버튼
        BuyTick = 3,        // V8 이하 저장 호환용 폐기 블록. V9 마이그레이션에서 Tap으로 교체
        BuyAttackSpeed = 4, // 공격 속도 업그레이드 버튼
        BuyCrit = 5,        // 치명타 확률 업그레이드 버튼
        BuyAmmo = 6,        // 탄약 수집 업그레이드 버튼
        BuyCritDamage = 7,  // 치명타 데미지 업그레이드 버튼
        BuyScrap = 8,       // 고철 수집 업그레이드 버튼
        BuyAmmoCap = 9,     // 탄약 최대치 업그레이드 버튼
        BuyArmor = 10,      // 방어력 업그레이드 버튼
        BuyRegen = 11,      // 체력 재생 업그레이드 버튼
        BuyPierce = 12,
        BuyDoubleShot = 13,
        BuyKnockback = 14,
        BuyBlast = 15,
        BuyBounce = 16,
        BuyExecute = 17,
        BuyBurst = 18,
        BuyRage = 19,
        BuyThorns = 20,
        BuyRepair = 21,
        BuyBarrier = 22,
        BuyFence = 23,
        BuyDodge = 24,
        BuyShock = 25,
        BuyLastStand = 26,
        BuyIncome = 27,
        BuyLoot = 28,
        BuySupplyRate = 29,
        BuyConserve = 30,
        BuyLucky = 31,
        BuyRecycle = 32,
        BuySupply = 33,
        BuyDiscount = 34,
        BuyInterest = 35,
        BuyGrenade = 36,
        BuyMine = 37,
        BuyTurret = 38,
        BuyFlame = 39,
        BuySniper = 40,
        BuyFreeze = 41,
        BuyGas = 42,
        BuyMissile = 43,
        BuyDrone = 44,
        BuyAirstrike = 45,
        BuyXp = 46,
    }

    /// <summary>
    /// 플레이어가 짠 매크로: 블록 실행 순서. 자동 실행 틱마다 다음 블록이 순서대로 실행되고
    /// 끝나면 처음부터 반복한다. 시뮬은 읽기만 한다.
    /// </summary>
    [Serializable]
    public sealed class RoutineConfig
    {
        public const int PresetCount = 3;
        readonly SimCommandType[][] _presets = new SimCommandType[PresetCount][];
        public int ActivePreset { get; private set; }
        public SimCommandType[] Slots
        {
            get => _presets[ActivePreset];
            set => _presets[ActivePreset] = value;
        }

        public RoutineConfig() => ResetPresets();
        public static RoutineConfig Default() => new RoutineConfig();

        public void ResetPresets()
        {
            ActivePreset = 0;
            _presets[0] = new[] { SimCommandType.Tap, SimCommandType.Tap, SimCommandType.BuyAttack, SimCommandType.BuyWall };
            _presets[1] = new[] { SimCommandType.Tap, SimCommandType.Tap, SimCommandType.Tap, SimCommandType.Tap };
            _presets[2] = new[] { SimCommandType.Tap, SimCommandType.Tap, SimCommandType.BuyXp };
        }

        public SimCommandType[] PresetAt(int index) => _presets[index];

        public bool SelectPreset(int index)
        {
            if (index < 0 || index >= PresetCount || ActivePreset == index) return false;
            ActivePreset = index;
            return true;
        }

        /// <summary>
        /// 슬롯 수 변경 (업그레이드로 확장 대비). 기존 순서를 보존하고 새 칸은 기본 블록(수동수집),
        /// 줄어들면 뒤쪽부터 잘린다. 시뮬은 길이를 modulo로 다루므로 커서 보정이 필요 없다.
        /// </summary>
        public void Resize(int count)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
            if (count == Slots.Length) return;

            var next = new SimCommandType[count];
            Array.Copy(Slots, next, Math.Min(Slots.Length, count));
            Slots = next;
        }
    }
}
