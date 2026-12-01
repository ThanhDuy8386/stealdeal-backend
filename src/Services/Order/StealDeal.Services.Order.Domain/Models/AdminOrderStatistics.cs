using System;
using System.Collections.Generic;

namespace StealDeal.Services.Order.Domain.Models;

public class AdminOrderStatistics
{
    public decimal ConfirmedOrderValue { get; set; }
    public int TotalOrders { get; set; }
    public int ActiveCustomers { get; set; }
    public int ActiveStores { get; set; }
    public Dictionary<string, int> StatusCounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
