using HarmonyLib;

namespace TownOfHost
{
    /// <summary>
    /// わかば村: マップ選択から反転したSKELD(dlekS ehT)を取り除く
    /// </summary>
    [HarmonyPatch(typeof(GameOptionsMapPicker), nameof(GameOptionsMapPicker.SetupMapButtons))]
    class GameOptionsMapPickerSetupMapButtonsPatch
    {
        public static void Prefix(GameOptionsMapPicker __instance)
        {
            // 反転SKELDが選択済みなら通常のSKELDにしておく(アイコンが無くなるため)
            if (Main.NormalOptions != null && Main.NormalOptions.MapId == (byte)MapNames.Dleks)
                Main.NormalOptions.MapId = (byte)MapNames.Skeld;

            var icons = __instance.AllMapIcons;
            if (icons == null) return;
            for (var i = icons.Count - 1; i >= 0; i--)
            {
                if (icons[i]?.Name == MapNames.Dleks) icons.RemoveAt(i);
            }
        }
    }
}
