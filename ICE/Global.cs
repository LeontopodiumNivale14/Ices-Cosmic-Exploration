global using Dalamud.Interface.Windowing;
global using Dalamud.Plugin;
global using Dalamud.Bindings.ImGui;
global using System.Linq;
global using System.Numerics;
global using System;
global using ICE.Enums;
global using ICE.Utilities;
global using ICE.Utilities.Sheets;
global using ICE.Scheduler;
global using ICE.Scheduler.Handlers;
global using ICE.Scheduler.Tasks;
global using static ICE.ICE;

// ChillCore (my shared library)
global using ChillCore;
global using ChillCore.Commands;
global using ChillCore.Configuration;
global using ChillCore.GameHelpers;
global using ChillCore.Logging;
global using ChillCore.Services;
global using ChillCore.Throttlers;
global using IceColor = ChillCore.Gui.IceColor;
global using IceGui = ChillCore.Gui.IceGui;
global using LifestreamIPC = ChillCore.IPC.Plugins.LifestreamIPC;
global using Notify = ChillCore.Gui.Notify;
global using PandoraIPC = ChillCore.IPC.Plugins.PandoraIPC;
global using Theme_Colors = ChillCore.Gui.Theme_Colors;
global using SelectIconString = ChillCore.Automation.AddonMaster.SelectIconString;
global using SelectString = ChillCore.Automation.AddonMaster.SelectString;
global using SelectYesno = ChillCore.Automation.AddonMaster.SelectYesno;
global using Talk = ChillCore.Automation.AddonMaster.Talk;

// ECommons. This is all that's left of it, for the things that ChillCore doesn't have yet
global using EcHelpers = ECommons.GenericHelpers; // only for TryGetAddonMaster, since it needs ECommons' version for the EcAddon ones
global using EcAddon = ECommons.UIHelpers.AddonMasterImplementations.AddonMaster;
global using FrameThrottler = ECommons.Throttlers.FrameThrottler;
