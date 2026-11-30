namespace Billing.Tests;

public sealed class BillingModelTests
{
    [Fact]
    public void Invoice_subscription_period_index_is_not_unique()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(Billing.Models.Invoice));

        Assert.NotNull(entity);

        var index = entity!.GetIndexes().Single(i =>
            i.Properties.Select(p => p.Name).SequenceEqual(new[]
            {
                nameof(Billing.Models.Invoice.OrganizationSubscriptionId),
                nameof(Billing.Models.Invoice.BillingPeriodStart),
                nameof(Billing.Models.Invoice.BillingPeriodEnd)
            }));

        Assert.False(index.IsUnique);
    }

    [Fact]
    public void Invoice_stripe_invoice_id_index_is_unique()
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(typeof(Billing.Models.Invoice));

        Assert.NotNull(entity);

        var index = entity!.GetIndexes().Single(i =>
            i.Properties.Select(p => p.Name).SequenceEqual(new[]
            {
                nameof(Billing.Models.Invoice.StripeInvoiceId)
            }));

        Assert.True(index.IsUnique);
    }

    private static BillingDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new BillingDbContext(options);
    }
}
