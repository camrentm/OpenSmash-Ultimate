using OpenSmash.Core;

namespace OpenSmash;

public sealed partial class MainWindow
{
    // Play Modded, before the plugin check (which reads the mods that are on): mods.json switched to the default preset's set,
    // or back to the player's own when no preset is the default (OpenSmash.Core.LaunchPresets.Plan). Play's own apply follows.
    // False: the game should not start.
    async Task<bool> SwitchPreset()
    {
        string root=RequireProject().Root;
        var presets=Surface.PresetsReload();
        if(presets.Presets.Count==0&&presets.Base==null)return true;   // (no presets, or a file this launcher does not read)
        string id=presets.Playing;
        var plan=presets.Plan(id,Surface.InstalledMods(),LaunchPresets.CodePatchesSetting(root));
        if(plan.Missing.Count>0){Surface.ShowPresetMissing(id,plan.Missing);return false;}
        if(plan.Changes)
        {
            // (the player's own set is written before the first switch, so a stop half way does not lose it)
            if(id!=LaunchPresets.AllId&&!SavePresets(presets,root))return false;
            string problem="";
            try
            {
                if(plan.TurnOff.Count>0)await ModCommand("switch",[..plan.TurnOff,"off"],refresh:false);
                if(plan.TurnOn.Count>0)await ModCommand("switch",[..plan.TurnOn,"on"],refresh:false);
                if(plan.CodePatches is bool patches)await ModCommand("switch",[LaunchPresets.CodePatchesName,patches?"on":"off"],refresh:false);
                else if(plan.ClearCodePatches)LaunchPresets.ClearCodePatchesSetting(root);
            }
            catch(Exception error){problem=error.Message;}
            await RefreshMods();
            if(problem.Length>0){Surface.Alert("Could not switch mods",problem);return false;}
        }
        presets.Played(id);
        return SavePresets(presets,root);
    }
    bool SavePresets(LaunchPresets presets,string root)
    {
        if(presets.Save(root))return true;
        Surface.Alert("Could not save","The presets could not be written to config/launch_presets.json.");
        return false;
    }
}
