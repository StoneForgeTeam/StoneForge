namespace StoneForge;

/// <summary>One of the game's traders - an NPC the player trades with (an <c>o_NPC</c>: a merchant, a smith, an
/// innkeeper... or a mod's <see cref="ModNpc"/>). Its prices are its multipliers on what it sells and what it pays
/// (<see cref="SellingPrices"/>, <see cref="BuyingPrices"/>: set them in <see cref="Traders.OnPrices"/>, as the game
/// works them out); its gold is what it can pay with while its trade window is open.</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public readonly struct Trader : IEquatable<Trader>
{
    internal Trader(Instance npc) => Npc = npc;

    /// <summary>The NPC.</summary>
    public Instance Npc { get; }
    /// <summary>The NPC's name in the game's data ("osbrook_merchant"): how the game keeps its stock - one per
    /// settlement.</summary>
    public string IdName => Npc.Get("id_name") is { Kind: GmKind.String } name ? name.AsString : "";
    /// <summary>Its game object's name ("o_npc_merchant_osbrook").</summary>
    public string ObjectName => Game.CallBuiltin("object_get_name", Npc.Get("object_index")).AsString;
    /// <summary>Its name as shown.</summary>
    public string Name => Npc.Get("name").AsString;
    /// <summary>Whether its trade window is open now.</summary>
    public bool IsOpen => Traders.Window is { IsNone: false } window && Instance.Of(window.Get("owner")).Id == Npc.Id;

    /// <summary>Its multiplier on the prices of what it sells (1: the game's; the game's own varies it by
    /// settlement and reputation). Set it in <see cref="Traders.OnPrices"/>: the game works it out again each time
    /// the trade window opens.</summary>
    public double SellingPrices
    {
        get => Npc.Get("SP_Mod").AsReal;
        set { var npc = Npc; npc["SP_Mod"] = value; }
    }

    /// <summary>Its multiplier on what it pays for what the player sells it, as <see cref="SellingPrices"/>.</summary>
    public double BuyingPrices
    {
        get => Npc.Get("BP_Mod").AsReal;
        set { var npc = Npc; npc["BP_Mod"] = value; }
    }

    /// <summary>The gold it has to pay with. Set only while its trade window is open (<see cref="IsOpen"/>): it's
    /// kept with its stock, which the game saves as the window closes.</summary>
    public int Gold
    {
        get => (int)Npc.Get("gold").AsReal;
        set
        {
            if (!IsOpen)
                throw new InvalidOperationException("A trader's gold can be set only while its trade window is open");
            int gold = Math.Max(0, value);
            var npc = Npc;
            npc["gold"] = gold;
            foreach (Instance bag in Instances.All(Traders.Asset("o_inv_moneybag_trade")))
                if (bag.Get("data").AsDsMap is { } data)
                    data["Stack"] = gold;
        }
    }

    /// <summary>What it has for sale while its trade window is open (<see cref="IsOpen"/>): each an item instance, as
    /// <see cref="Item"/>s are (its <c>data</c> map: "idName", "Stack"...; its <c>price</c> as shown). Empty while
    /// it's closed.</summary>
    public IReadOnlyList<Instance> Stock
    {
        get
        {
            if (!IsOpen || Traders.Window is not { IsNone: false } window || window.Get("slot_list").AsDsList is not { } list)
                return Array.Empty<Instance>();
            var items = new List<Instance>();
            for (int i = 0; i < list.Count; i++)
                if (Instance.Of(list[i]) is { IsNone: false } item && item.Exists)
                    items.Add(item);
            return items;
        }
    }

    public bool Equals(Trader other) => Npc.Id == other.Npc.Id;
    public override bool Equals(object? obj) => obj is Trader other && Equals(other);
    public override int GetHashCode() => Npc.Id;
    public override string ToString() => IdName.Length > 0 ? IdName : ObjectName;
}

/// <summary>The game's traders: what they sell (a mod's items in their stock), their prices, what they'll buy, and the
/// player's trades with them.
/// <code>
/// // Every smith sells two of the mod's blades each restock:
/// context.Traders.Sell(blade, count: 2, at: t => t.ObjectName.Contains("smith"));
/// context.Traders.OnPrices(t => t.SellingPrices *= 0.9);            // everything 10% cheaper
/// context.Traders.OnBought(trade => context.Log($"Bought for {trade.Price}"));
/// </code>
/// Stock is the game's way: made when the trade window opens after the trader restocks (the game restocks each trader
/// every few days), saved with it, sold at its prices.</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public static class Traders
{
    private sealed record Stock(ModContext Context, string Item, int Count, Func<Trader, bool>? At, ItemQuality Quality);

    private static readonly List<Stock> Stocks = new();

    /// <summary>The trader whose trade window is open now (null: none).</summary>
    public static Trader? Open => Window is { IsNone: false } window && Instance.Of(window.Get("owner")) is { IsNone: false } npc
        ? new Trader(npc) : null;

    /// <summary>An NPC as a trader (null: not an NPC).</summary>
    public static Trader? Of(Instance npc)
    {
        int obj = Asset("o_NPC");
        if (npc.IsNone || !npc.Exists || obj < 0)
            return null;
        int index = npc.Get("object_index").AsInt;
        return index == obj || Game.CallBuiltin("object_is_ancestor", index, obj).AsBool ? new Trader(npc) : null;
    }

    /// <summary>Opens trading with an NPC, as its Trade option does (any open dialogue closed first). False if it isn't
    /// an NPC, or a trade or menu is already open.</summary>
    public static bool OpenTrade(Instance npc)
    {
        if (Of(npc) is null || Window is { IsNone: false })
            return false;
        if (Asset("o_dialogue") is int dialogue && dialogue >= 0 && Game.CallBuiltin("instance_exists", dialogue).AsBool)
            Game.CallScript("scr_close_dialog", npc);
        Game.CallBuiltinTrusted("event_user", npc, npc, 14);
        return Window is { IsNone: false };
    }

    /// <summary>Closes the trade window as its close button does (its stock saved). False if none is open.</summary>
    public static bool CloseTrade()
    {
        if (Window is not { IsNone: false } window)
            return false;
        Game.CallBuiltinTrusted("event_user", window, window, 15);
        return true;
    }

    /// <summary>Puts <paramref name="count"/> of an item in traders' stock each time they restock: a weapon or armour
    /// (the game's by its name, or a mod's by its ID), or one of the game's other items by its o_inv_ object's name less
    /// "o_inv_" ("wine") - as <see cref="Items.Give(string, ItemQuality, double?)"/> names them. <paramref name="at"/>
    /// picks the traders (default: every one). Call it from <see cref="IStoneMod.Load"/>; it goes with the mod. Dispose
    /// what it returns to stop putting it in (what's in stock already stays).</summary>
    public static IDisposable Sell(ModContext context, string item, int count = 1, Func<Trader, bool>? at = null, ItemQuality quality = ItemQuality.Rolled)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrWhiteSpace(item);
        if (count <= 0)
            throw new ArgumentOutOfRangeException(nameof(count), "A trader sells at least one");
        return AddStock(new Stock(context, ModIdentity.ToGameKey(item), count, at, quality));
    }

    private static IDisposable AddStock(Stock stock)
    {
        Stocks.Add(stock);
        // (By reference: two mods' stock alike are records equal by value.)
        return new Registration(() =>
        {
            int at = Stocks.FindIndex(s => ReferenceEquals(s, stock));
            if (at >= 0)
                Stocks.RemoveAt(at);
        });
    }

    /// <summary>Puts one of a mod's weapons or armour in traders' stock, as <see cref="Sell(ModContext, string, int, Func{Trader, bool}?, ItemQuality)"/>.</summary>
    public static IDisposable Sell(ModContext context, ModItem item, int count = 1, Func<Trader, bool>? at = null, ItemQuality quality = ItemQuality.Rolled)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Sell(context, item.Id.Length > 0 ? item.Id : context.ContentId(item.Key), count, at, quality);
    }

    /// <summary>Puts one of a mod's consumables in traders' stock, as <see cref="Sell(ModContext, string, int, Func{Trader, bool}?, ItemQuality)"/>.</summary>
    public static IDisposable Sell(ModContext context, Consumable consumable, int count = 1, Func<Trader, bool>? at = null)
    {
        ArgumentNullException.ThrowIfNull(consumable);
        return AddStock(new Stock(context, consumable.GameKey, count > 0 ? count : throw new ArgumentOutOfRangeException(nameof(count)), at, ItemQuality.Rolled));
    }

    /// <summary>Runs as the game works out a trader's prices (each time its trade window opens): set its
    /// <see cref="Trader.SellingPrices"/> and <see cref="Trader.BuyingPrices"/> here. Dispose what it returns to remove
    /// the handler.</summary>
    public static IDisposable OnPrices(ModContext context, Action<Trader> adjust)
    {
        ArgumentNullException.ThrowIfNull(adjust);
        return context.OnScript("scr_trade_parametrs_update", after: call =>
        {
            if (Of(call.Self) is { } trader)
                adjust(trader);
        });
    }

    /// <summary>Decides whether a trader will buy an item from the player: return true or false, or null to leave it
    /// to the game (by default it buys what its trade buys - its categories, tiers and quality). Dispose what it returns
    /// to remove the handler.</summary>
    public static IDisposable Buys(ModContext context, Func<TradeOffer, bool?> decide)
    {
        ArgumentNullException.ThrowIfNull(decide);
        return context.OnScript("scr_is_buying", after: call =>
        {
            if (call.Args.Length > 0 && Of(Instance.Of(call.Args[0])) is { } trader && decide(new TradeOffer(trader, call.Self)) is bool buys)
                call.Result = buys;
        });
    }

    /// <summary>Runs as the player buys an item from a trader: the trader, the item, and what the player paid. Dispose
    /// what it returns to remove the handler.</summary>
    public static IDisposable OnBought(ModContext context, Action<TradeEvent> handler) => OnTrade(context, bought: true, handler);

    /// <summary>Runs as the player sells an item to a trader: the trader, the item, and what the trader paid. Dispose what
    /// it returns to remove the handler.</summary>
    public static IDisposable OnSold(ModContext context, Action<TradeEvent> handler) => OnTrade(context, bought: false, handler);

    private static IDisposable OnTrade(ModContext context, bool bought, Action<TradeEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        // (A trade done is the trader's gold changed: up by what the player paid, down by what it paid.)
        var before = new Stack<(Trader? Trader, int Gold, bool ToTrader, Instance Item)>();
        return context.OnScript("scr_trade_item", before: call =>
        {
            var trader = Open;
            // (The game passes the trade window's object, or the window itself.)
            bool toTrader = false;
            if (call.Args.Length > 0 && Window is { IsNone: false } window)
            {
                GmValue target = call.Args[0];
                toTrader = (target.Kind == GmKind.Real && target.AsInt == Asset("o_trade_inventory"))
                    || (target.Kind == GmKind.Instance && Instance.Of(target).Id == window.Id);
            }
            before.Push((trader, trader?.Gold ?? 0, toTrader, call.Args.Length > 2 ? Instance.Of(call.Args[2]).Persist() : default));
            return false;
        }, after: _ =>
        {
            if (before.Count == 0)
                return;
            var (trader, gold, toTrader, item) = before.Pop();
            if (trader is not { } t || toTrader == bought)
                return;
            int now = Open is { } still ? still.Gold : gold;
            int paid = bought ? now - gold : gold - now;
            // (Refused - not enough gold, nowhere to put it: no gold moved, no trade.)
            if (paid > 0)
                handler(new TradeEvent(t, item, paid));
        });
    }

    internal static void RemoveMod(string mod) => Stocks.RemoveAll(s => s.Context.Id == mod);

    // ---- the loader ----

    // The trader whose stock is being made now: its trade window opening (o_NPC's user event 14) after it restocked.
    private static Instance _restocking;

    internal static void Install(ModContext loader)
    {
        loader.OnCode("gml_Object_o_NPC_Other_24", before: (npc, _) =>
        {
            _restocking = default;
            if (Stocks.Count > 0 && Window is not { IsNone: false })
            {
                try
                {
                    if (Game.CallScript("scr_npc_get_global_info", npc, "is_restock").AsBool)
                        _restocking = npc.Persist();
                }
                catch (Exception e) { Game.Log("Traders: couldn't read a trader's restock: " + e.Message); }
            }
            return false;
        }, after: (_, _) => _restocking = default);
        // The window's items gathered (its user event 1) - the game's stock made: the mods' go in too, and are its
        // stock as the game's is (marked, saved, priced).
        loader.OnCode("gml_Object_o_trade_inventory_Other_11", before: (window, _) =>
        {
            if (_restocking.IsNone || Instance.Of(window.Get("owner")).Id != _restocking.Id)
                return false;
            var trader = new Trader(_restocking);
            _restocking = default;
            foreach (var stock in Stocks.ToArray())
            {
                try
                {
                    if (stock.At != null && !stock.At(trader))
                        continue;
                    for (int i = 0; i < stock.Count; i++)
                        if (!AddTo(window, stock))
                        {
                            stock.Context.Log($"Traders: no item \"{stock.Item}\" to sell");
                            break;
                        }
                }
                catch (Exception e) { stock.Context.Log($"Traders: couldn't stock \"{stock.Item}\": {e.Message}"); }
            }
            return false;
        });
    }

    private static bool AddTo(Instance window, Stock stock)
    {
        int obj = Asset("o_inv_" + stock.Item);
        GmValue item = obj >= 0 && Game.CallBuiltin("object_exists", obj).AsBool
            ? Game.CallScript("scr_inventory_add_item", window, obj)
            : Game.CallScript("scr_inventory_add_weapon", window, stock.Item, (int)stock.Quality, true, true, true, true);
        if (Instance.Of(item) is not { IsNone: false } made)
            return false;
        made["identified"] = true;
        return true;
    }

    internal static Instance? Window => Asset("o_trade_inventory") is int obj && obj >= 0 ? Instances.All(obj).FirstOrDefault() is { IsNone: false } w ? w : null : null;

    internal static int Asset(string name)
    {
        GmValue index = Game.CallBuiltin("asset_get_index", name);
        return index.Kind == GmKind.Real ? index.AsInt : -1;
    }
}

/// <summary>Traders accessed through <see cref="ModContext.Traders"/>: what's registered goes with the mod.</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed class ModTraders
{
    private readonly ModContext _context;
    internal ModTraders(ModContext context) => _context = context;

    /// <inheritdoc cref="Traders.Sell(ModContext, string, int, Func{Trader, bool}?, ItemQuality)"/>
    public IDisposable Sell(string item, int count = 1, Func<Trader, bool>? at = null, ItemQuality quality = ItemQuality.Rolled)
        => Traders.Sell(_context, item, count, at, quality);
    /// <inheritdoc cref="Traders.Sell(ModContext, ModItem, int, Func{Trader, bool}?, ItemQuality)"/>
    public IDisposable Sell(ModItem item, int count = 1, Func<Trader, bool>? at = null, ItemQuality quality = ItemQuality.Rolled)
        => Traders.Sell(_context, item, count, at, quality);
    /// <inheritdoc cref="Traders.Sell(ModContext, Consumable, int, Func{Trader, bool}?)"/>
    public IDisposable Sell(Consumable consumable, int count = 1, Func<Trader, bool>? at = null) => Traders.Sell(_context, consumable, count, at);
    /// <inheritdoc cref="Traders.OnPrices"/>
    public IDisposable OnPrices(Action<Trader> adjust) => Traders.OnPrices(_context, adjust);
    /// <inheritdoc cref="Traders.Buys"/>
    public IDisposable Buys(Func<TradeOffer, bool?> decide) => Traders.Buys(_context, decide);
    /// <inheritdoc cref="Traders.OnBought"/>
    public IDisposable OnBought(Action<TradeEvent> handler) => Traders.OnBought(_context, handler);
    /// <inheritdoc cref="Traders.OnSold"/>
    public IDisposable OnSold(Action<TradeEvent> handler) => Traders.OnSold(_context, handler);
    /// <inheritdoc cref="Traders.Open"/>
    public Trader? Open => Traders.Open;
    /// <inheritdoc cref="Traders.Of"/>
    public Trader? Of(Instance npc) => Traders.Of(npc);
    /// <inheritdoc cref="Traders.OpenTrade"/>
    public bool OpenTrade(Instance npc) => Traders.OpenTrade(npc);
    /// <inheritdoc cref="Traders.CloseTrade"/>
    public bool CloseTrade() => Traders.CloseTrade();
}

/// <summary>A trade the player made with a trader (<see cref="Traders.OnBought"/>, <see cref="Traders.OnSold"/>).</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed class TradeEvent
{
    internal TradeEvent(Trader trader, Instance item, int price)
    {
        Trader = trader;
        Item = item;
        Price = price;
    }

    /// <summary>The trader.</summary>
    public Trader Trader { get; }
    /// <summary>The item (kept by id).</summary>
    public Instance Item { get; }
    /// <summary>What was paid for it: by the player for one bought, by the trader for one sold.</summary>
    public int Price { get; }
}

/// <summary>An item the player offers a trader, for a mod to decide whether it's bought (<see cref="Traders.Buys"/>).</summary>
[System.Diagnostics.CodeAnalysis.Experimental(Experiments.Id, UrlFormat = Experiments.Url)]
public sealed class TradeOffer
{
    internal TradeOffer(Trader trader, Instance item)
    {
        Trader = trader;
        Item = item;
    }

    /// <summary>The trader.</summary>
    public Trader Trader { get; }
    /// <summary>The item offered.</summary>
    public Instance Item { get; }
}
