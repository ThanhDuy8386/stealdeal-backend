using Microsoft.EntityFrameworkCore;
using O = StealDeal.Services.Order;
using S = StealDeal.Services.Store;

namespace PurchaseFlow.Tests;

internal sealed class StoreDbCatalogClient(
    DbContextOptions<S.Infrastructure.Persistence.ApplicationDbContext> storeOptions)
    : O.Application.Services.Interfaces.IStoreCatalogClient
{
    public async Task<O.Application.DTOs.Response.StoreClientResponse?> GetStoreAsync(
        Guid storeId,
        CancellationToken cancellationToken = default)
    {
        await using var db = new S.Infrastructure.Persistence.ApplicationDbContext(storeOptions);
        var store = await db.StoreProfiles.AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null)
            return null;

        return new O.Application.DTOs.Response.StoreClientResponse
        {
            Id = store.Id,
            OwnerId = store.OwnerId,
            Name = store.Name,
            IsActive = store.IsActive,
            IsVerify = store.IsVerify
        };
    }

    public async Task<O.Application.DTOs.Response.StoreBagClientResponse?> GetBagAsync(
        Guid bagId,
        CancellationToken cancellationToken = default)
    {
        await using var db = new S.Infrastructure.Persistence.ApplicationDbContext(storeOptions);
        var bag = await db.SurpriseBags.AsNoTracking()
            .Include(b => b.Store)
            .SingleOrDefaultAsync(b => b.Id == bagId, cancellationToken);

        if (bag is null)
            return null;

        return new O.Application.DTOs.Response.StoreBagClientResponse
        {
            Id = bag.Id,
            StoreId = bag.StoreId,
            StoreName = bag.Store?.Name ?? string.Empty,
            Name = bag.Name,
            SalePrice = bag.SalePrice,
            QuantityRemaining = bag.QuantityRemaining,
            Status = bag.Status,
            PickupStartTime = bag.PickupStartTime,
            PickupEndTime = bag.PickupEndTime,
            ExpiryDate = bag.ExpiryDate
        };
    }
}

internal sealed class AllowAllIdentityClient : O.Application.Services.Interfaces.IIdentityClient
{
    public Task<O.Application.DTOs.Response.PurchaseEligibilityClientResponse> GetPurchaseEligibilityAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new O.Application.DTOs.Response.PurchaseEligibilityClientResponse
        {
            Score = 100,
            Tier = "Good",
            CanCreateOrder = true,
            MaxPendingOrders = 10
        });
    }
}
