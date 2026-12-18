using UnityEngine;

namespace ZBD.View
{
    /// <summary>
    /// Resources/Art 스프라이트 로더. 임포트 설정은 ArtImportSettings가 관리한다.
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
