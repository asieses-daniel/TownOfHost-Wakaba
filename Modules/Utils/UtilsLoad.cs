using System.IO;
using System.Reflection;
using UnityEngine;

namespace TownOfHost
{
    #region Sprite
    public static class UtilsSprite
    {
        public static Sprite LoadSprite(string path, float pixelsPerUnit = 1f)
        {
            Sprite sprite = null;
            try
            {
                var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(path);
                if (stream == null) return null;
                var texture = new Texture2D(1, 1, TextureFormat.ARGB32, false);
                using MemoryStream ms = new();
                stream.CopyTo(ms);
                ImageConversion.LoadImage(texture, ms.ToArray());
                sprite = Sprite.Create(texture, new(0, 0, texture.width, texture.height), new(0.5f, 0.5f), pixelsPerUnit);
            }
            catch
            {
                Logger.Error($"\"{path}\"の読み込みに失敗しました。", "LoadSprite");
            }
            return sprite;
        }

        /// <summary>わかば村: 白い四角(色は SpriteRenderer.color で付ける)</summary>
        public static Sprite CreateWhiteSprite(int width, int height, float pixelsPerUnit = 1f)
        {
            var texture = new Texture2D(width, height, TextureFormat.ARGB32, false);
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    texture.SetPixel(x, y, Color.white);
            texture.Apply();
            return Sprite.Create(texture, new(0, 0, width, height), new(0.5f, 0.5f), pixelsPerUnit);
        }

        /// <summary>
        /// わかば村: 画像ファイルを使わずに丸いマーカーを描く(白で描くので、色は SpriteRenderer.color で付ける)
        /// </summary>
        public static Sprite CreateCircleSprite(int size, float pixelsPerUnit, float outlineRatio = 0.12f)
        {
            var texture = new Texture2D(size, size, TextureFormat.ARGB32, false);
            var center = (size - 1) / 2f;
            var radius = size / 2f;
            var inner = radius * (1f - outlineRatio);
            var outline = new Color(0.1f, 0.1f, 0.1f, 1f);
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var dist = Vector2.Distance(new(x, y), new(center, center));
                    texture.SetPixel(x, y, dist > radius ? Color.clear : (dist > inner ? outline : Color.white));
                }
            texture.Apply();
            return Sprite.Create(texture, new(0, 0, size, size), new(0.5f, 0.5f), pixelsPerUnit);
        }
    }
}
#endregion