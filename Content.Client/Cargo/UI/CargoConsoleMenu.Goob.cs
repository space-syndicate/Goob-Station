using Content.Client.Message;
using Content.Goobstation.Shared.Economy;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Robust.Shared.Utility;
using static Content.Shared.Cargo.SharedCargoSystem; // CorvaxGoob

namespace Content.Client.Cargo.UI;

public sealed partial class CargoConsoleMenu
{
    private bool _goobPersonal;
    private PersonalOrderBalanceMessage? _goobPersonalBalance;

    private void GoobInitialize()
    {
        _goobPersonal = _entityManager.HasComponent<PersonalOrderConsoleComponent>(_owner);
        if (!_goobPersonal)
            return;

        TabContainer.SetTabVisible(1, false);
        AccountNameLabel.SetMarkup(Loc.GetString("personal-order-console-no-account"));
    }

    public void GoobSetPersonalBalance(PersonalOrderBalanceMessage message)
    {
        _goobPersonalBalance = message;
        AccountNameLabel.SetMarkup(message.HasAccount
            ? Loc.GetString("personal-order-console-account", ("name", FormattedMessage.EscapeText(message.OwnerName)), ("number", message.AccountNumber))
            : Loc.GetString("personal-order-console-no-account"));
    }

    private int GoobGetBalance(Entity<StationBankAccountComponent> station, CargoOrderConsoleComponent console)
    {
        if (_goobPersonal)
            return _goobPersonalBalance?.Balance ?? 0;

        var account = GoobResolveAccount(station.Comp, console.Account); // CorvaxGoob
        var balance = _cargoSystem.GetBalanceFromAccount(station.AsNullable(), account); // CorvaxGoob-Edit
        return Math.Max(0, balance - GoobGetReserve(station, console));
    }

    private int GoobGetReserve(Entity<StationBankAccountComponent> station, CargoOrderConsoleComponent console) // CorvaxGoob-Edit
    {
        if (_goobPersonal
            || !_entityManager.TryGetComponent<StationEconomyComponent>(station.Owner, out var economy) // CorvaxGoob-Edit
            || economy.TreasuryAccount != GoobResolveAccount(station.Comp, console.Account)) // CorvaxGoob-Edit
            return 0;

        return economy.Reserve;
    }

    private string GoobGetPointsText(Entity<StationBankAccountComponent> station, CargoOrderConsoleComponent console, int balance) // CorvaxGoob-Edit
    {
        var reserve = GoobGetReserve(station, console);
        return reserve > 0
            ? Loc.GetString("cargo-console-menu-points-amount-reserved", ("amount", balance), ("reserved", reserve))
            : Loc.GetString("cargo-console-menu-points-amount", ("amount", balance));
    }

    private void GoobDecorateOrderRow(CargoOrderRow row, CargoOrderData order)
    {
        if (order.GoobPrepaid)
            row.Title.Text = Loc.GetString("cargo-console-menu-order-row-prepaid", ("title", row.Title.Text ?? string.Empty));
    }
}
