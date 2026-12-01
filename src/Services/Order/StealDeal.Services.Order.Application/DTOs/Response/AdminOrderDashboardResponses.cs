using System;
using System.Collections.Generic;

namespace StealDeal.Services.Order.Application.DTOs.Response;

public class AdminOrderStatisticsResponse
{
    public string Period { get; set; } = string.Empty;
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }
    public decimal ConfirmedOrderValue { get; set; }
    public int TotalOrders { get; set; }
    public int ActiveCustomers { get; set; }
    public int ActiveStores { get; set; }
    public AdminOrderStatusCountsResponse StatusCounts { get; set; } = new();
}

public class AdminOrderStatusCountsResponse
{
    public int Pending { get; set; }
    public int Confirmed { get; set; }
    public int NoShow { get; set; }
    public int Cancelled { get; set; }
    public int InventoryReservationFailed { get; set; }
    public int PaymentFailed { get; set; }
}

public class PagedOrdersResponse
{
    public List<OrderResponse> Items { get; set; } = new();
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
}
