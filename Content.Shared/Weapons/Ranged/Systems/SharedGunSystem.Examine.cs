using System.Collections.Generic;
using Content.Shared.Examine;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.Shared.Weapons.Ranged.Systems;

// ВАЖНО: должен быть abstract partial, как в основном файле
public abstract partial class SharedGunSystem
{
    private void InitializeExamine()
    {
        SubscribeLocalEvent<GunComponent, GetVerbsEvent<ExamineVerb>>(OnGunExamineVerb);
    }

    private void OnGunExamineVerb(EntityUid uid, GunComponent component, GetVerbsEvent<ExamineVerb> args)
    {
        if (!component.ShowExamineText)
            return;

        if (!Examine.IsInDetailsRange(args.User, uid))
            return;

        var entries = new List<ExamineEntry>();

        // Всегда показываем базовые характеристики
        // ИСПРАВЛЕНО: используем правильный конструктор с priority (0f) и FormattedMessage
        entries.Add(new ExamineEntry(
            Loc.GetString("gun-examine-projectile-speed", ("value", component.ProjectileSpeedModified.ToString("F1"))),
            0f,
            FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-projectile-speed", ("value", component.ProjectileSpeedModified.ToString("F1"))))));

        entries.Add(new ExamineEntry(
            Loc.GetString("gun-examine-min-angle", ("value", component.MinAngleModified.Degrees.ToString("F2"))),
            0f,
            FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-min-angle", ("value", component.MinAngleModified.Degrees.ToString("F2"))))));

        entries.Add(new ExamineEntry(
            Loc.GetString("gun-examine-max-angle", ("value", component.MaxAngleModified.Degrees.ToString("F2"))),
            0f,
            FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-max-angle", ("value", component.MaxAngleModified.Degrees.ToString("F2"))))));

        entries.Add(new ExamineEntry(
            Loc.GetString("gun-examine-angle-increase", ("value", component.AngleIncreaseModified.Degrees.ToString("F2"))),
            0f,
            FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-angle-increase", ("value", component.AngleIncreaseModified.Degrees.ToString("F2"))))));

        entries.Add(new ExamineEntry(
            Loc.GetString("gun-examine-angle-decay", ("value", component.AngleDecayModified.Degrees.ToString("F2"))),
            0f,
            FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-angle-decay", ("value", component.AngleDecayModified.Degrees.ToString("F2"))))));

        // Скорострельность только для полуавтоматического или автоматического режима
        if ((component.AvailableModes & (SelectiveFire.SemiAuto | SelectiveFire.FullAuto)) != 0)
        {
            entries.Add(new ExamineEntry(
                Loc.GetString("gun-examine-fire-rate", ("value", component.FireRateModified.ToString("F1"))),
                0f,
                FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-fire-rate", ("value", component.FireRateModified.ToString("F1"))))));
        }

        // Очередь только если доступна
        if ((component.AvailableModes & SelectiveFire.Burst) != 0)
        {
            entries.Add(new ExamineEntry(
                Loc.GetString("gun-examine-shots-per-burst", ("value", component.ShotsPerBurstModified.ToString("F0"))),
                0f,
                FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-shots-per-burst", ("value", component.ShotsPerBurstModified.ToString("F0"))))));

            entries.Add(new ExamineEntry(
                Loc.GetString("gun-examine-burst-fire-rate", ("value", component.BurstFireRateModified.ToString("F1"))),
                0f,
                FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-burst-fire-rate", ("value", component.BurstFireRateModified.ToString("F1"))))));

            entries.Add(new ExamineEntry(
                Loc.GetString("gun-examine-burst-cooldown", ("value", component.BurstCooldownModified.ToString("F2"))),
                0f,
                FormattedMessage.FromUnformatted(Loc.GetString("gun-examine-burst-cooldown", ("value", component.BurstCooldownModified.ToString("F2"))))));
        }

        Examine.AddDetailedExamineVerb(
            args,
            component,
            entries,
            Loc.GetString("gun-examine-detail-verb"),
            "/Textures/Interface/examine-star.png",
            Loc.GetString("gun-examine-detail-verb"));
    }
}
