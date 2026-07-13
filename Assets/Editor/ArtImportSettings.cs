using UnityEditor;
using UnityEngine;

/// <summary>
/// Resources/Art 아래 PNG의 임포트 설정을 강제한다:
/// 단일 스프라이트, PPU 64(타일 1장 = 1 월드유닛), FullRect(타일드 드로 모드용), 밉맵 없음.
/// 에셋을 폴더에 넣기만 하면 코드(ArtLibrary)에서 바로 로드 가능한 상태가 된다.
/// </summary>
public sealed class ArtImportSettings : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/Art/")) return;

        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 64f;
        importer.filterMode = FilterMode.Bilinear;
        importer.mipmapEnabled = false;

        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
    }
}
