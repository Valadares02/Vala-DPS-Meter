using AionDps.Core.Model;

namespace AionDps.Core.Engine;

public readonly record struct Notification(NotificationKind Kind, ProcKind Proc, string Name, int Value, ushort SkillId, PlayerClass Class, string Other = "", PlayerClass OtherClass = PlayerClass.Unknown);
