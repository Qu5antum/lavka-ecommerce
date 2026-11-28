using App.Database;
using App.DTOs;
using App.Enum;
using App.Models;
using Microsoft.EntityFrameworkCore;

namespace App.Repositories;


public interface IOrderRepository : IBaseRepository<Order>
{
    Task<IEnumerable<OrderResponseDto>> GetOrdersByUserIdAsync(
        Guid userId, 
        DateTime? FromDate, 
        DateTime? ToDate, 
        int Limit = 50, 
        int Offset = 0, 
        CancellationToken cancellationToken = default);
    Task<Order?> GetOrderWithItemsById(
        Guid orderId,
        CancellationToken cancellationToken = default);
    Task<List<OrderResponseDto>> GetOrdersWithStatus(
        DateTime? FromDate,
        DateTime? ToDate,
        OrderStatus? status = null, 
        int Limit = 50, 
        int Offset = 0,
        CancellationToken cancellationToken = default);
    Task<int> GetPendingOrdersCountAsync(CancellationToken cancellationToken = default);
    Task<List<OrderResponseWithOutItemsDto>> GetOrdersOfSellerAsync(
        Guid sellerId, 
        DateTime? FromDate, 
        DateTime? ToDate, 
        int Limit = 50, 
        int Offset = 0, 
        CancellationToken cancellationToken = default);
    Task<OrderResponseWithItemsAndUser?> GetOrderOfSellerAsync(
        Guid sellerId, 
        Guid orderId,
        CancellationToken cancellationToken = default);
}


public class OrderRepository(AppDbContext context) : BaseRepository<Order>(context), IOrderRepository
{
    private readonly AppDbContext _context = context;

    public async Task<IEnumerable<OrderResponseDto>> GetOrdersByUserIdAsync(
        Guid userId, 
        DateTime? FromDate, 
        DateTime? ToDate, 
        int Limit = 50, 
        int Offset = 0, 
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IQueryable<Order> query = _context.Orders
            .AsNoTracking()
            .Where(o => o.userId == userId);

        if (FromDate.HasValue) query = query.Where(o => o.CreatedAt >= FromDate.Value);
        if (ToDate.HasValue) query = query.Where(o => o.CreatedAt <= ToDate.Value);

        return await query
            .Include(o => o.orderItems)
            .Select(o => new OrderResponseDto
            {
                Id = o.Id,
                userId = o.userId,
                TotalAmount = o.TotalAmount,
                status = o.status,
                orderItems = o.orderItems
                .Select(i => new OrderItemResponseDto
                {
                    Id = i.Id,
                    orderId = i.orderId,
                    productId = i.productId,
                    ProductName = i.ProductName,
                    Price = i.Price,
                    Quantity = i.Quantity,
                    CreatedAt = i.CreatedAt,
                    UpdatedAt = i.UpdatedAt
                }).ToList(),
                CreatedAt = o.CreatedAt,
                UpdatedAt = o.UpdatedAt
            })
            .Skip(Offset)
            .Take(Limit)
            .ToListAsync();
    }

    public async Task<Order?> GetOrderWithItemsById(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await _context.Orders
            .Include(o => o.orderItems)
            .FirstOrDefaultAsync(o => o.Id == orderId);
    }

    public async Task<List<OrderResponseDto>> GetOrdersWithStatus(
        DateTime? FromDate,
        DateTime? ToDate,
        OrderStatus? status = null, 
        int Limit = 50, 
        int Offset = 0,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IQueryable<Order> query = _context.Orders
            .AsNoTracking();

        if (FromDate.HasValue) query = query.Where(o => o.CreatedAt >= FromDate.Value);
        if (ToDate.HasValue) query = query.Where(o => o.CreatedAt <= ToDate.Value);

        if (status.HasValue)
        {
            query = query.Where(o => o.status == status.Value); 
        }

        query = query
            .OrderByDescending(o => o.CreatedAt)
            .ThenBy(o => o.Id)
            .Skip(Offset)
            .Take(Limit);

        var result = await query.Select(o => new OrderResponseDto
            {
                Id = o.Id,
                userId = o.userId,
                TotalAmount = o.TotalAmount,
                status = o.status,
                orderItems = o.orderItems
                    .Select(i => new OrderItemResponseDto
                    {
                        Id = i.Id,
                        orderId = i.orderId,
                        productId = i.productId,
                        ProductName = i.ProductName,
                        Price = i.Price,
                        Quantity = i.Quantity,
                        CreatedAt = i.CreatedAt,
                        UpdatedAt = i.UpdatedAt
                    }).ToList(),
                CreatedAt = o.CreatedAt,
                UpdatedAt = o.UpdatedAt
            })
            .ToListAsync();

        return result;
    }

    public async Task<int> GetPendingOrdersCountAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await _context.Orders
            .Where(o => o.status == OrderStatus.Pending)
            .Select(o => o.Id)
            .CountAsync();
    }

    public async Task<List<OrderResponseWithOutItemsDto>> GetOrdersOfSellerAsync(
        Guid sellerId, 
        DateTime? FromDate, 
        DateTime? ToDate, 
        int Limit = 50, 
        int Offset = 0, 
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IQueryable<Order> query = _context.Orders
            .AsNoTracking()
            .Where(o => o.orderItems.Any(oi => oi.Product.SellerProfileId == sellerId));

        if (FromDate.HasValue) query = query.Where(o => o.CreatedAt >= FromDate.Value);
        if (ToDate.HasValue) query = query.Where(o => o.CreatedAt <= ToDate.Value);

        return await query
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new OrderResponseWithOutItemsDto
            {
                Id = o.Id,
                userId = o.userId,
                TotalAmount = o.TotalAmount,
                status = o.status,
                CreatedAt = o.CreatedAt,
                UpdatedAt = o.UpdatedAt,
            })
            .Skip(Offset)
            .Take(Limit)
            .ToListAsync();
    }

    public async Task<OrderResponseWithItemsAndUser?> GetOrderOfSellerAsync(
        Guid sellerId, 
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var order = await _context.Orders
            .AsNoTracking()
            .Where(o => o.Id == orderId && o.orderItems.Any(oi => oi.Product.SellerProfileId == sellerId))
            .Include(o => o.User)
            .Include(o => o.orderItems)
            .Select(o => new OrderResponseWithItemsAndUser 
            {
                Id = o.Id,
                TotalAmount = o.TotalAmount,
                status = o.status,
                CreatedAt = o.CreatedAt,
                UpdatedAt = o.UpdatedAt,
                orderItems = o.orderItems
                    .Select(item => new OrderItemResponseDto
                    {
                        Id = item.Id,
                        orderId = item.orderId,
                        productId = item.productId,
                        ProductName = item.ProductName,
                        Price = item.Price,
                        Quantity = item.Quantity,
                        CreatedAt = item.CreatedAt,
                        UpdatedAt = item.UpdatedAt
                    })
                    .ToList(), 
                User = o.User == null ? null : new UserPreviewResponseDto
                {
                    Id = o.User.Id,
                    UserName = o.User.UserName,
                    Email = o.User.Email
                }
            })
            .FirstOrDefaultAsync();

        if (order is null)
        {
            return null; 
        }

        return order;
    }
}