using UnityEngine;

namespace ZBD.View
{
    /// <summary>
    /// Resources/Art 스프라이트 로더. 에셋은 Kenney "Top-down Shooter" 팩(CC0) 기반 —
    /// 임포트 설정은 에디터의 ArtImportSettings가 강제한다 (PPU 64 = 타일 1장이 1 월드유닛).
    /// </summary>
    public static class ArtLibrary
    {
        public static Sprite Load(string name)
        {
            var sprite = Resources.Load<Sprite>("Art/" + name);
            if (sprite == null)
            {
                Debug.LogError($"[Art] Resources/Art/{name}.png 스프라이트를 찾을 수 없습니다.");
            }
            return sprite;
        }
    }
}
