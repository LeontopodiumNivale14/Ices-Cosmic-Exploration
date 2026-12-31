namespace ICE.ConfigFiles;

public partial class Config
{
    /// <summary>
    /// Null until you pick one yourself. Until then it goes by what's installed, and AutoHook if you have both. <br></br>
    /// Use FishingHandler.InUse to know which one it actually is
    /// </summary>
    public FishingPlugin? FishingPlugin { get; set; } = null;
}
