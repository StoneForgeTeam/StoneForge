using StoneForge;

public sealed class TradersTests
{
    [Fact]
    public void Stock_needs_an_item_and_a_count()
    {
        var context = new ModContext("traders_test");
        Assert.Throws<ArgumentException>(() => Traders.Sell(context, " "));
        Assert.Throws<ArgumentOutOfRangeException>(() => Traders.Sell(context, "Drifter Sword", count: 0));
        Assert.Throws<ArgumentNullException>(() => Traders.OnPrices(context, null!));
        Assert.Throws<ArgumentNullException>(() => Traders.OnBought(context, null!));
        Traders.Sell(context, "Drifter Sword", 2, t => t.IdName == "osbrook_merchant");
        Traders.RemoveMod(context.Id);
    }
}
