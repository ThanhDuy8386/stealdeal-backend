using System.Text.Json;
using StealDeal.Services.Order.Application.DTOs.Events;
using StealDeal.Services.Order.Application.DTOs.Requests;
using StealDeal.Services.Order.Application.DTOs.Response;
using StealDeal.Services.Order.Application.Services;
using StealDeal.Services.Order.Application.Services.Interfaces;
using StealDeal.Services.Order.Domain.Interfaces;
using StealDeal.Services.Order.Domain.Models;

namespace Order.Tests;

public class OrderServiceTests
{
    [Fact]
    public async Task CreateOrderAsync_ValidRequest_QueuesEventAndSavesOnce()
    {
        var buyerId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var bagId = Guid.NewGuid();

        var store = new StoreClientResponse
        {
            Id = storeId,
            OwnerId = Guid.NewGuid(),
            Name = "Sample Store",
            IsActive = true,
            IsVerify = true
        };
        var bag = new StoreBagClientResponse
        {
            Id = bagId,
            StoreId = storeId,
            StoreName = "Sample Store",
            Name = "Fresh Bag",
            SalePrice = 69,
            QuantityRemaining = 5,
            Status = "Active",
            PickupStartTime = DateTime.UtcNow.AddHours(1),
            PickupEndTime = DateTime.UtcNow.AddHours(3),
            ExpiryDate = DateTime.UtcNow.AddDays(1)
        };

        var orders = new OrderRepositoryFake();
        var outbox = new OutboxRepositoryFake();
        var unitOfWork = new UnitOfWorkFake(orders, outbox);
        var catalogClient = new StoreCatalogClientFake(store, bag);
        var identityClient = new IdentityClientFake();
        var service = new OrderService(
            orders, unitOfWork, outbox, catalogClient, identityClient);

        var result = await service.CreateOrderAsync(
            buyerId,
            "access-token",
            new CreateOrderRequest
            {
                StoreId = storeId,
                StoreNameSnapshot = "Sample Store",
                ContactNameSnapshot = "Test Buyer",
                ContactPhoneSnapshot = "0123456789",
                DeliveryType = "Pickup",
                DeliveryAddress = "",
                Items =
                [
                    new CreateOrderItemRequest
                    {
                        BagId = bagId,
                        BagNameSnapshot = "Fresh Bag",
                        UnitPriceSnapshot = 69,
                        Quantity = 2
                    }
                ]
            });

        var order = Assert.IsType<OrderProfile>(orders.Added);
        Assert.Equal(order.Id, result.Id);
        Assert.Equal(buyerId, order.UserId);
        Assert.Equal(storeId, order.StoreId);
        Assert.Equal("Pending", order.Status);
        Assert.Equal(138m, order.TotalAmount);

        var message = Assert.IsType<OutboxMessage>(outbox.Added);
        Assert.Equal("order.created", message.RoutingKey);
        Assert.Equal("OrderCreatedEvent", message.EventType);
        Assert.Equal("Pending", message.Status);

        var payload = JsonSerializer.Deserialize<CreateOrderEvent>(message.Payload);
        Assert.NotNull(payload);
        Assert.Equal(order.Id, payload!.OrderId);
        Assert.Equal(buyerId, payload.UserId);
        Assert.Equal(storeId, payload.StoreId);
        Assert.Equal(138m, payload.TotalAmount);

        var item = Assert.Single(payload.Items);
        Assert.Equal(bagId, item.SurpriseBagId);
        Assert.Equal(2, item.Quantity);

        Assert.Equal(1, unitOfWork.SaveCalls);
        Assert.True(unitOfWork.HadOrderAndMessageAtSave);
    }

    private sealed class StoreCatalogClientFake(
        StoreClientResponse store,
        StoreBagClientResponse bag) : IStoreCatalogClient
    {
        public Task<StoreClientResponse?> GetStoreAsync(
            Guid storeId, CancellationToken cancellationToken = default)
            => Task.FromResult<StoreClientResponse?>(storeId == store.Id ? store : null);

        public Task<StoreBagClientResponse?> GetBagAsync(
            Guid bagId, CancellationToken cancellationToken = default)
            => Task.FromResult<StoreBagClientResponse?>(bagId == bag.Id ? bag : null);
    }

    private sealed class IdentityClientFake : IIdentityClient
    {
        public Task<PurchaseEligibilityClientResponse> GetPurchaseEligibilityAsync(
            string accessToken, CancellationToken cancellationToken = default)
            => Task.FromResult(new PurchaseEligibilityClientResponse
            {
                Score = 100,
                Tier = "Good",
                CanCreateOrder = true,
                MaxPendingOrders = 5
            });
    }

    private sealed class OrderRepositoryFake : IOrderRepository
    {
        public OrderProfile? Added { get; private set; }

        public Task AddAsync(OrderProfile order)
        {
            Added = order;
            return Task.CompletedTask;
        }

        public Task<int> CountPendingForUpdateAsync(
            Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult(0);

        public Task<OrderProfile?> GetByIdAsync(Guid id)
            => throw new NotSupportedException();

        public Task<IEnumerable<OrderProfile>> GetByUserIdAsync(Guid userId)
            => throw new NotSupportedException();

        public Task<IEnumerable<OrderProfile>> GetByStoreIdAsync(Guid storeId)
            => throw new NotSupportedException();

        public void Update(OrderProfile order)
            => throw new NotSupportedException();

        public Task<bool> TryUpdatePendingStatusAsync(
            Guid orderId, string status, DateTime updatedAtUtc,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<bool> TryMarkNoShowAsync(
            Guid orderId, DateTime pickupDeadlineUtc, DateTime occurredAtUtc,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<AdminOrderStatistics> GetAdminStatisticsAsync(
            DateTime? fromUtc, DateTime? toUtc,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<(List<OrderProfile> Items, int TotalCount)> GetPagedAsync(
            int page, int pageSize, string? status,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    private sealed class OutboxRepositoryFake : IOutboxMessageRepository
    {
        public OutboxMessage? Added { get; private set; }

        public Task AddAsync(OutboxMessage message)
        {
            Added = message;
            return Task.CompletedTask;
        }

        public Task<List<OutboxMessage>> GetPendingBatchAsync(int batchSize)
            => throw new NotSupportedException();

        public void Update(OutboxMessage message)
            => throw new NotSupportedException();
    }

    private sealed class UnitOfWorkFake(
        OrderRepositoryFake orders,
        OutboxRepositoryFake outbox) : IUnitOfWork
    {
        public int SaveCalls { get; private set; }
        public bool HadOrderAndMessageAtSave { get; private set; }

        public Task<int> SaveChangesAsync()
        {
            SaveCalls++;
            HadOrderAndMessageAtSave =
                orders.Added is not null && outbox.Added is not null;
            return Task.FromResult(2);
        }

        public async Task ExecuteInTransactionAsync(
            Func<Task> action, CancellationToken cancellationToken = default)
        {
            await action();
            await SaveChangesAsync();
        }
    }
}
