using System;
using BepInEx.Configuration;

namespace CharacterBridge;

internal sealed partial class WorkshopRuntime
{
    // ConfigurationManager reads these fields by name. Persistent keys stay
    // separate from translated display names and the current tab.
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable = false;
        public bool HideDefaultButton, retired;
        public Action ClearFace = null;
        public Action<ConfigEntryBase> CustomDrawer;
        public string Category, DispName;
        public int Order;
        public bool? ShowRangeAsPercent, IsAdvanced = null;
    }
}
