using System;

namespace AionDps.Gui.Views;

internal sealed record SettingsActions(Action<int> RowSize, Action<double> Scale, Action<int> Opacity, Action<bool> Numbers, Action<string> Skin, Action<bool> Lock, Action<bool> ClickThrough, Action ResetPosition, Action NewFight, Action NewSession, Action ResetMeter, Action? Setup, Action About, Action<bool> FitHeight, Action<int> VisibleRows, Action Notifications, Action<bool> ShowKillApPopups, Action<bool> ShowInstanceEnemiesPopup, Action<bool> AutoNewSessionOnMapChange, Action<bool> IgnoreDamageItems, Action<bool> PvpSessionsOnly, Action<bool> SaveInstanceSessionsOnly, Action<double> ApMultiplier, Action SavedSessions, Action<string> FriendlyColor, Action<string> EnemyColor);
