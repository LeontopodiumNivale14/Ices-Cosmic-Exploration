using ChillCore.Gui;

namespace ICE.ConfigFiles;

public partial class Config : IIceUiConfig
{
    public int ConfigVersion = 1;
    public int Config_Versioning { get; set; } = 2;
    public bool OldConfigMigrateV1 = false;

    public void Save()
    {
        IceConfig.Save();
    }

    public void SaveDebounced()
    {
        IceConfig.SaveDebounced();
    }
}
