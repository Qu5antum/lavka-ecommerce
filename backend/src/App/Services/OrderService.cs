using App.DTOs;
using App.Exceptions;
using App.Models;
using App.Repositories;
using App.Transactions;
using App.Enum;
using Microsoft.EntityFrameworkCore;
using App.Services.Caching;
using App.State;

namespace App.Services;


public interface IOrderService
{
    Task<OrderResponseDto> CreateOrderAsync(
        Guid userId, 
        CancellationToken cancellationToken = default);
    Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(
        Guid userId, 
        FilterRequest filterRequest, 
        CancellationToken cancellationToken = default);
    Task<OrderResponseDto> GetOrderByUserIdAsync(
        Guid userId, 
        Guid orderId,
        CancellationToken cancellationToken = default);
    Task<bool> CancelOrderAsync(
        Guid userId, 
        Guid orderId, 
        CancellationToken cancellationToken = default);
    Task<List<OrderResponseWithOutItemsDto>> GetOrdersOfSellerAsync(
        Guid sellerUserId, 
        FilterRequest filterRequest, 
        CancellationToken cancellationToken = default);
    Task<bool> UpdateOrderStatusAsync(
        Guid orderId, 
        UpdateOrderStatusDto orderStatusDto,
        CancellationToken cancellationToken = default);
    Task<List<OrderResponseDto>> GetOrdersForAdminAsync(
        FilterRequest filterRequest, 
        OrderStatus? status = null, 
        CancellationToken cancellationToken = default);
    Task<OrderResponseDto> GetOrderAdminAsync(
        Guid orderId, 
        CancellationToken cancellationToken = default);
    Task<OrderResponseWithItemsAndUser> GetOrderOfSellerWithItemAndUserAsync(
        Guid userId, 
        Guid orderId,
        CancellationToken cancellationToken = default);
}


public class OrderService : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly ICartRepository _cartRepository;
    private readonly IProductRepository _productRepository;
    private readonly ISellerProfileRepository _sellerRepository;
    private readonly INotificationRepository _notificationRepository;
    private readonly ILogger<OrderService> _logger;
    private readonly IHelperService _helper;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IRedisCacheService _cache;

    private static string GetOrdersCacheKeyByUser(
        Guid userId,
        DateTime? fromDate,
        DateTime? toDate,
        int limit,
        int offset)
    {
        var fromTicks = fromDate?.Ticks.ToString() ?? "null";
        var toTicks = toDate?.Ticks.ToString() ?? "null";

        return $"orders:{userId}:from={fromTicks}:to={toTicks}:limit={limit}:offset={offset}";
    }

    private static string GetOrderCacheKeyByOrderIdAndUser(Guid userId, Guid orderId)
    {
        return $"order:{userId}:{orderId}";
    }

    private static string GetOrdersCacheKeyOfSeller(
        Guid sellerUserId,
        DateTime? fromDate,
        DateTime? toDate,
        int limit,
        int offset)
    {
        var fromTicks = fromDate?.Ticks.ToString() ?? "null";
        var toTicks = toDate?.Ticks.ToString() ?? "null";

        return $"orders:seller:{sellerUserId}:from={fromTicks}:to={toTicks}:limit={limit}:offset={offset}";
    }

    private static string GetOrdersCacheKey(
        OrderStatus? status,
        DateTime? fromDate,
        DateTime? toDate,
        int limit,
        int offset)
    {
        var fromTicks = fromDate?.Ticks.ToString() ?? "null";
        var toTicks = toDate?.Ticks.ToString() ?? "null";

        return $"orders:status:{status}:from={fromTicks}:to={toTicks}:limit={limit}:offset={offset}";
    }

    private static string GetOrderCacheKey(Guid orderId)
    {
        return $"orders:{orderId}";
    }

    private static string GetProductsCacheKey()
    {
        return "products:all";
    }

    private static string GetProductCacheKeyById(Guid productId)
    {
        return $"products:{productId}";
    }

    private static string GetProductsOutOfStockCacheyKey()
    {
        return "products:outOfStock";
    }

    private static string GetCartItemsCacheKeyByUser(Guid userId)
    {
        return $"cartItems:{userId}";
    }

    private static string GetGeneralAnalyticsCacheKey()
    {
        return "analytics:general:all";
    }

    private static string GetOrderWithItemsByIdAndUserIdCachKey(Guid userId, Guid orderId)
    {
        return $"orderSeller:{orderId}:user:{userId}";
    }
    
    public OrderService
    (
        IOrderRepository orderRepository, 
        ICartRepository cartRepository, 
        IProductRepository productRepository, 
        ISellerProfileRepository sellerRepository,
        INotificationRepository notificationRepository,
        ILogger<OrderService> logger, 
        IHelperService helper, 
        IUnitOfWork unitOfWork,
        IRedisCacheService cache
    )
    {
        _orderRepository = orderRepository;
        _cartRepository = cartRepository;
        _productRepository = productRepository;
        _sellerRepository = sellerRepository;
        _notificationRepository = notificationRepository;
        _logger = logger;
        _helper = helper;
        _unitOfWork = unitOfWork;
        _cache = cache;
    }
    
    public async Task<OrderResponseDto> CreateOrderAsync(
        Guid userId, 
        CancellationToken cancellationToken = default)
    {
        await _helper.GetUserOr404(userId);

        var cartWithItems = await _cartRepository.GetCartWithItemsByUserIdAsync(userId);

        if (cartWithItems == null)
        {
            _logger.LogWarning("Cart not found by user: {userId}", userId);
            throw new NotFoundException("Cart not found");
        }

        if (cartWithItems.Items.Count == 0)
        {
            _logger.LogWarning("Cart can't be empty: {cartId}", cartWithItems.Id);
            throw new BadRequestException("Cart can't be empty");
        }

        await _unitOfWork.BeginTransactionAsync();
        
        try
        {
            decimal totalAmount = 0;
            var orderItems = new List<OrderItem>();
            var productIds = cartWithItems.Items.Select(i => i.ProductId).ToList();

            var products = await _productRepository.GetObjectsByMultipleIdsAsync(productIds);

            if (products.Count() != productIds.Count())
            {
                _logger.LogWarning("Some products not found in list: {productsIds}", productIds);
                throw new NotFoundException("Some products not found in list");
            }

            var productDict = products.ToDictionary(p => p.Id);
            var firstProductId = cartWithItems.Items.First().ProductId;
            var sellerProfileId = productDict[firstProductId].SellerProfileId;

            var sellerUserId = await _sellerRepository.GetUserIdBySellerProfileId(sellerProfileId);

            if (sellerUserId == Guid.Empty)
            {
                _logger.LogInformation("User id of seller not found: {sellerId}", sellerProfileId);
                throw new NotFoundException("User not found by seller");
            }

            foreach (var item in cartWithItems.Items)
            {
                if (!productDict.TryGetValue(item.ProductId, out var product))
                {
                    _logger.LogInformation("Product with ID not found: {productId}", item.ProductId);
                    throw new NotFoundException("Product not found");
                }

                if (product.Stock < item.Quantity)
                {
                    _logger.LogWarning($"Not enough stock for product {product.Name}. Available: {product.Stock}, requested: {item.Quantity}, Product id: {product.Id}");
                    throw new BadRequestException($"Not enough stock for product {product.Name}. Available: {product.Stock}, requested: {item.Quantity}");
                }

                decimal itemTotal = product.Price * item.Quantity;
                totalAmount += itemTotal;

                orderItems.Add(new OrderItem
                {
                    productId = product.Id,
                    ProductName = product.Name,
                    Price = product.Price,
                    Quantity = item.Quantity
                });

                product.Stock -= item.Quantity;
            }

            var newOrder = new Order
            {
                userId = userId,
                TotalAmount = totalAmount,
                status = OrderStatus.Pending,
                orderItems = orderItems 
            };

            await _orderRepository.CreateAsync(newOrder); 
            _logger.LogInformation("New order prepared with {count} items: {orderId}", orderItems.Count, newOrder.Id);

            var cacheTasks = orderItems.Select(item => _cache.RemoveDataAsync(GetProductCacheKeyById(item.productId)));
            await Task.WhenAll(cacheTasks);

            _logger.LogInformation("Products cache cleared for order: {orderId}", newOrder.Id);

            await _cartRepository.ClearCartAsync(cartWithItems.Id);

            var notification = new Notification
            {
                UserId = userId,
                Title = "New order",
                Message = $"Successfull order create: {newOrder.Id}",
            };

            await _notificationRepository.CreateAsync(notification);

            var sellerNotification = new Notification
            {
                UserId = sellerUserId,
                Title = "New Order Item",
                Message = $"A product from your store has been ordered in Order #{newOrder.Id}.",
                Type = NotificationType.System
            };

            await _notificationRepository.CreateAsync(sellerNotification);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();

            _logger.LogInformation("Order successfully created, order ID: {orderId}, user ID: {userId}", newOrder.Id, userId);

            await _cache.InvalidateUserOrdersAsync(userId, cancellationToken);

            _logger.LogInformation("User orders removed from redis cache, user ID: {userId}", userId);

            await _cache.InvalidateSellerOrdersAsync(sellerUserId, cancellationToken);
            await _cache.InvalidateOrdersWithStatusAsync(newOrder.status, cancellationToken);

            await _cache.RemoveDataAsync(GetGeneralAnalyticsCacheKey());

            _logger.LogInformation("Orders deleted from redis cache: {userId}", userId);

            await _cache.RemoveDataAsync(GetProductsCacheKey());
            await _cache.RemoveDataAsync(GetProductsOutOfStockCacheyKey());

            _logger.LogInformation("Products deleted from redis cache");

            await _cache.RemoveDataAsync(GetCartItemsCacheKeyByUser(userId));

            _logger.LogInformation("Cart items of user removed from redis cache: {userId}", userId);

            return new OrderResponseDto
            {
                Id = newOrder.Id,
                userId = newOrder.userId,
                TotalAmount = newOrder.TotalAmount,
                status = newOrder.status,
                CreatedAt = newOrder.CreatedAt,
                UpdatedAt = newOrder.UpdatedAt,
                orderItems = newOrder.orderItems.Select(item => new OrderItemResponseDto
                {
                    Id = item.Id,               
                    orderId = item.orderId,     
                    productId = item.productId, 
                    ProductName = item.ProductName,
                    Price = item.Price,        
                    Quantity = item.Quantity   
                }).ToList()
            };
        }
        catch (DbUpdateException ex)
        {
            await _unitOfWork.RollbackAsync();
            _logger.LogError(ex, "A database error occurred while creating the order: {Message}.", ex.Message);
            throw new DatabaseException("Could not create the order to the database.");
        }
    }

    public async Task<List<OrderResponseDto>> GetOrdersByUserIdAsync(
        Guid userId, 
        FilterRequest filterRequest, 
        CancellationToken cancellationToken = default)
    {
        await _helper.GetUserOr404(userId);

        var cacheKey = GetOrdersCacheKeyByUser(
            userId, 
            filterRequest.FromDate, 
            filterRequest.ToDate, 
            filterRequest.Limit, 
            filterRequest.Offset);

        var cachedOrder = await _cache.GetDataAsync<List<OrderResponseDto>>(cacheKey, cancellationToken);

        if (cachedOrder is not null)
        {
            _logger.LogInformation("Order retrieved from redis cache");
            return cachedOrder;
        } 

        DateTime? normalizedFrom = _helper.DateTimeRoundToMinutes(filterRequest.FromDate, 5);
        DateTime? normalizedTo = _helper.DateTimeRoundToMinutes(filterRequest.ToDate, 5);
        int normalizedLimit = _helper.ClampLimit(filterRequest.Limit);

        var orders = await _orderRepository.GetOrdersByUserIdAsync(
            userId, 
            normalizedFrom, 
            normalizedTo, 
            normalizedLimit, 
            filterRequest.Offset,
            cancellationToken);

        var result =  orders.Select(order => new OrderResponseDto
        {
            Id = order.Id,
            userId = order.userId,
            TotalAmount = order.TotalAmount,
            status = order.status,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
            orderItems = order.orderItems.Select(item => new OrderItemResponseDto
            {
                Id = item.Id,              
                orderId = item.orderId,    
                productId = item.productId, 
                ProductName = item.ProductName,
                Price = item.Price,       
                Quantity = item.Quantity   
            }).ToList()
        }).ToList();

        await _cache.SetDataAsync(
            cacheKey,
            result,
            TimeSpan.FromMinutes(5),
            cancellationToken
        );

        _logger.LogInformation("Successfull response of orders: {userId}", userId);
        
        return result;
    }

    public async Task<OrderResponseDto> GetOrderByUserIdAsync(
        Guid userId, 
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        await _helper.GetUserOr404(userId);

        var cacheKey = GetOrderCacheKeyByOrderIdAndUser(userId, orderId);

        var cachedOrder = await _cache.GetDataAsync<OrderResponseDto>(cacheKey);

        if(cachedOrder is not null)
        {
            _logger.LogInformation("Order retrieved from redis cache, order ID: {orderId}, user ID: {userId}", orderId, userId);
            return cachedOrder;
        }

        var order = await _orderRepository.GetOrderWithItemsById(orderId);

        if (order == null)
        {
            _logger.LogWarning("Order not found: {orderId}", orderId);
            throw new NotFoundException("Order not found");
        }

        if (order.userId != userId)
        {
            _logger.LogWarning("Order does not belong to user, order ID: {orderId}, user ID: {userId}", orderId, userId);
            throw new BadRequestException("Order does not belong to user");
        }

        var result = new OrderResponseDto
        {
            Id = order.Id,
            userId = order.userId,
            TotalAmount = order.TotalAmount,
            status = order.status,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
            orderItems = order.orderItems.Select(item => new OrderItemResponseDto
            {
                Id = item.Id,
                orderId = item.orderId,
                productId = item.productId,
                ProductName = item.ProductName,
                Price = item.Price,
                Quantity = item.Quantity
            }).ToList()
        };

        await _cache.SetDataAsync(
            cacheKey,
            result,
            TimeSpan.FromMinutes(5)
        );

        _logger.LogInformation("Successfully retrieved order: {orderId}", orderId);
        
        return result;
    }

    public async Task<bool> CancelOrderAsync(
        Guid userId, 
        Guid orderId, 
        CancellationToken cancellationToken = default)
    {
        await _helper.GetUserOr404(userId);
        
        var order = await _orderRepository.GetOrderWithItemsById(orderId);

        if (order == null)
        {
            _logger.LogWarning("Order not found by this id: {orderId}", orderId);
            throw new NotFoundException("Order not found");
        }

        if (order.userId != userId)
        {
            _logger.LogWarning("Order does not belong to user, user ID: {userId}, order ID: {orderId}", userId, orderId);
            throw new BadRequestException("Order does not belong to user");
        }

        if (order.status > OrderStatus.Paid)
        {
            _logger.LogWarning("Cannot cancel order before Paid stage, order ID: {orderId}, status: {status}", orderId, order.status);
            throw new BadRequestException("Orders cannot be cancelled before the Paid stage.");
        }

        await _unitOfWork.BeginTransactionAsync();
        
        try
        {
            var productIds = order.orderItems.Select(i => i.productId).ToList();

            var products = await _productRepository.GetObjectsByMultipleIdsAsync(productIds);

            var productDict = products.ToDictionary(p => p.Id);

            if (products.Count() != productIds.Count())
            {
                _logger.LogInformation("Some products are missing: {productsIds}", productIds);
                throw new NotFoundException("Some products are missing");
            }

            var firstProductId = order.orderItems.First().productId;
            var sellerProfileId = productDict[firstProductId].SellerProfileId;

            var sellerUserId = await _sellerRepository.GetUserIdBySellerProfileId(sellerProfileId);

            if (sellerUserId == Guid.Empty)
            {
                _logger.LogInformation("User id of seller not found: {sellerId}", sellerProfileId);
                throw new NotFoundException("User not found by seller");
            }

            foreach (var item in order.orderItems)
            {
                var product = productDict[item.productId];

                product.Stock += item.Quantity; 
                product.UpdatedAt = DateTime.UtcNow;

                await _cache.RemoveDataAsync(GetProductCacheKeyById(product.Id));

                _logger.LogInformation("Product deleted from redis cache: {productId}", product.Id);
            }

            order.status = OrderStatus.Cancelled;
            order.UpdatedAt = DateTime.UtcNow;

            var notification = new Notification
            {
                UserId = userId,
                Title = "Order cancel",
                Message = $"Order cancelled: {orderId}",
            };

            await _notificationRepository.CreateAsync(notification);

            var sellerNotification = new Notification
            {
                UserId = sellerUserId,
                Title = "Order Cancelled",
                Message = $"An order from your store has been canceled. Order ID: #{orderId}.",
                Type = NotificationType.System
            };

            await _notificationRepository.CreateAsync(sellerNotification);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();

            _logger.LogWarning("Order was cancelled, user ID: {userId}, order ID: {orderId}", userId, orderId);

            await _cache.InvalidateUserOrdersAsync(userId, cancellationToken);
            await _cache.InvalidateSellerOrdersAsync(sellerUserId, cancellationToken);
            await _cache.InvalidateOrdersWithStatusAsync(order.status, cancellationToken);

            _logger.LogInformation("Order deleted from redis cache: {userId}", userId);

            await _cache.InvalidateSellerOrdersAsync(sellerUserId, cancellationToken);
            
            await _cache.RemoveDataAsync(GetProductsCacheKey());
            await _cache.RemoveDataAsync(GetProductsOutOfStockCacheyKey());
            await _cache.RemoveDataAsync(GetOrderCacheKeyByOrderIdAndUser(userId, orderId));
            await _cache.RemoveDataAsync(GetOrderWithItemsByIdAndUserIdCachKey(sellerProfileId, orderId));

            _logger.LogInformation("Products deleted from redis cache");

            return true;
        }
        catch (DbUpdateException ex)
        {
            await _unitOfWork.RollbackAsync();
            _logger.LogError(ex, "A database error occurred while cancelling the order: {Message}.", ex.Message);
            throw new DatabaseException("Could not cancel the order to the database.");
        }
    }

    public async Task<List<OrderResponseWithOutItemsDto>> GetOrdersOfSellerAsync(
        Guid sellerUserId, 
        FilterRequest filterRequest, 
        CancellationToken cancellationToken = default)
    {
        var seller = await _sellerRepository.GetSellerProfileByUserIdAsync(sellerUserId);

        if (seller == null)
        {
            _logger.LogWarning("Seller not found by user ID: {userId}", sellerUserId);
            throw new NotFoundException("Seller not found by user");
        }

        var cacheKey = GetOrdersCacheKeyOfSeller(
            sellerUserId, 
            filterRequest.FromDate, 
            filterRequest.ToDate, 
            filterRequest.Limit, 
            filterRequest.Offset);

        var cachedOrders = await _cache.GetDataAsync<List<OrderResponseWithOutItemsDto>>(cacheKey);

        if (cachedOrders is not null)
        {
            _logger.LogInformation("Orders retrieved from redis cache: {userId}", sellerUserId);
            return cachedOrders;
        }

        DateTime? normalizedFrom = _helper.DateTimeRoundToMinutes(filterRequest.FromDate, 5);
        DateTime? normalizedTo = _helper.DateTimeRoundToMinutes(filterRequest.ToDate, 5);
        int normalizedLimit = _helper.ClampLimit(filterRequest.Limit);

        var orders = await _orderRepository.GetOrdersOfSellerAsync(
            seller.Id,
            normalizedFrom,
            normalizedTo,
            normalizedLimit,
            filterRequest.Offset,
            cancellationToken
        );

        var result = orders.Select(order => new OrderResponseWithOutItemsDto
        {
            Id = order.Id,
            userId = order.userId,
            TotalAmount = order.TotalAmount,
            status = order.status,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
        }).ToList();

        await _cache.SetDataAsync(
            cacheKey,
            result,
            TimeSpan.FromMinutes(5)
        );

        _logger.LogInformation("Successfully retrieved orders for seller: {sellerProfileId}", seller.Id);

        return result;
    }

    public async Task<OrderResponseWithItemsAndUser> GetOrderOfSellerWithItemAndUserAsync(
        Guid userId, 
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        await _helper.GetUserOr404(userId);

        var cacheKey = GetOrderWithItemsByIdAndUserIdCachKey(userId, orderId);

        var cachedOrder = await _cache.GetDataAsync<OrderResponseWithItemsAndUser>(cacheKey);

        if (cachedOrder is not null)
        {
            _logger.LogInformation("Order fetched from redis cache, order ID: {orderId}, user ID: {userId}", orderId, userId);
            return cachedOrder;
        }

        var seller = await _sellerRepository.GetSellerProfileByUserIdAsync(userId);

        if (seller is null)
        {
            _logger.LogInformation("Seller not found by user ID: {userId}", userId);
            throw new NotFoundException("Seller not found");
        }

        var order = await _orderRepository.GetOrderOfSellerAsync(seller.Id, orderId, cancellationToken);

        if (order is null)
        {
            _logger.LogInformation("Order not found: {orderId}", orderId);
            throw new NotFoundException("Order not found");
        }

        await _cache.SetDataAsync(
            cacheKey, 
            order,
            TimeSpan.FromMinutes(5)
        );

        return order;
    }

    public async Task<bool> UpdateOrderStatusAsync(Guid orderId, UpdateOrderStatusDto orderStatusDto, CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetOrderWithItemsById(orderId);
        
        if (order == null)
        {
            _logger.LogWarning("Order not found by this id: {orderId}", orderId);
            throw new NotFoundException("Order not found");
        }

        OrderStatusState.ValidateTransition(order.status, orderStatusDto.Status);

        await _unitOfWork.BeginTransactionAsync();
        
        try
        {
            string notificationTitleForUser = string.Empty;
            string notificationMessageForUser = string.Empty;
            string notificationTitleForSeller = string.Empty;
            string notificationMessageForSeller = string.Empty;
            NotificationType notificationType = NotificationType.General;

            var productIds = order.orderItems.Select(p => p.productId).ToList();

            var products = await _productRepository.GetObjectsByMultipleIdsAsync(productIds);

            if (products.Count() != productIds.Count())
            {
                _logger.LogInformation("Some products are missing: {productsIds}", productIds);
                throw new NotFoundException("Some products are missing");
            }

            var productDict = products.ToDictionary(p => p.Id);
            
            var firstProductId = order.orderItems.First().productId;
            var sellerProfileId = productDict[firstProductId].SellerProfileId;

            var sellerUserId = await _sellerRepository.GetUserIdBySellerProfileId(sellerProfileId);

            if (sellerUserId == Guid.Empty)
            {
                _logger.LogInformation("User id of seller not found: {sellerId}", sellerProfileId);
                throw new NotFoundException("User not found by seller");
            }

            if (orderStatusDto.Status == OrderStatus.Cancelled)
            {
                foreach (var item in order.orderItems)
                {
                    var product = productDict[item.productId];

                    product.Stock += item.Quantity;
                    product.UpdatedAt = DateTime.UtcNow;

                    await _cache.RemoveDataAsync(GetProductCacheKeyById(product.Id));

                    _logger.LogInformation("Product deleted from redis cache: {productId}", product.Id);
                }

                order.status = orderStatusDto.Status;
                order.UpdatedAt = DateTime.UtcNow;

                notificationTitleForUser = "Order cancelled";
                notificationMessageForUser = $"You're order cancelled order ID: {orderId}";
                notificationTitleForSeller = "Order cancelled";
                notificationMessageForSeller = $"Order was cancelled order ID: {orderId}";
                notificationType = NotificationType.OrderCancelled;

                await _cache.InvalidateUserOrdersAsync(order.userId, cancellationToken);
                await _cache.InvalidateSellerOrdersAsync(sellerUserId, cancellationToken);
                await _cache.InvalidateOrdersWithStatusAsync(order.status, cancellationToken);

                await _cache.RemoveDataAsync(GetOrderCacheKey(orderId));
                await _cache.RemoveDataAsync(GetOrderCacheKeyByOrderIdAndUser(order.userId, orderId));
                await _cache.RemoveDataAsync(GetOrderWithItemsByIdAndUserIdCachKey(sellerProfileId, orderId));

                _logger.LogInformation("Orders deleted from redis cache");
                _logger.LogInformation("Order was cancelled by Moderator order ID: {orderId}", orderId);

                await _cache.RemoveDataAsync(GetProductsCacheKey());
                await _cache.RemoveDataAsync(GetProductsOutOfStockCacheyKey());

                _logger.LogInformation("Products deleted from redis cache");
            }

            else if (orderStatusDto.Status == OrderStatus.Shipped)
            {
                notificationTitleForUser = "Order shiped";
                notificationMessageForUser = $"You're order shiped order ID: {orderId}";
                notificationTitleForSeller = "Order shiped";
                notificationMessageForSeller = $"Order shiped order ID: {orderId}";
                notificationType = NotificationType.OrderShipped;
            }

            else if (orderStatusDto.Status == OrderStatus.Delivered)
            {
                notificationTitleForUser = "Order delivered";
                notificationMessageForUser = $"You're order delivered order ID: {orderId}";
                notificationTitleForSeller = "Order delivered";
                notificationMessageForSeller = $"Order delivered order ID: {orderId}";
                notificationType = NotificationType.OrderShipped;
            }

            var newNotificationForUser = new Notification
            {
                UserId = order.userId, 
                Title = notificationTitleForUser,
                Message = notificationMessageForUser,
                Type = notificationType,
            };

            await _notificationRepository.CreateAsync(newNotificationForUser);

            var newNotificationForSeller = new Notification
            {
                UserId = sellerUserId,
                Title = notificationTitleForSeller,
                Message = notificationMessageForSeller,
                Type = notificationType
            };

            await _notificationRepository.CreateAsync(newNotificationForSeller);

            order.status = orderStatusDto.Status;
            order.UpdatedAt = DateTime.UtcNow;

            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitAsync();

            _logger.LogWarning("Order status updated successfully: {orderId}", orderId);

            return true;
        }
        catch (DbUpdateException ex)
        {
            await _unitOfWork.RollbackAsync();
            _logger.LogError(ex, "A database error occurred while updating status of order: {Message}.", ex.Message);
            throw new DatabaseException("Could not update status of order in the database.");
        }
    }

    public async Task<List<OrderResponseDto>> GetOrdersForAdminAsync(FilterRequest filterRequest, OrderStatus? status = null, CancellationToken cancellationToken = default)
    {
        var cacheKey = GetOrdersCacheKey(
            status, 
            filterRequest.FromDate, 
            filterRequest.ToDate, 
            filterRequest.Limit, 
            filterRequest.Offset);

        var cachedOrders = await _cache.GetDataAsync<List<OrderResponseDto>>(cacheKey);
        
        if (cachedOrders is not null)
        {
            _logger.LogInformation("Products retrieved from redis cache");
            return cachedOrders;
        }

        DateTime? normalizedFrom = _helper.DateTimeRoundToMinutes(filterRequest.FromDate, 5);
        DateTime? normalizedTo = _helper.DateTimeRoundToMinutes(filterRequest.ToDate, 5);
        int normalizedLimit = _helper.ClampLimit(filterRequest.Limit);

        var orders = await _orderRepository.GetOrdersWithStatus(
            normalizedFrom, 
            normalizedTo, 
            status, 
            normalizedLimit, 
            filterRequest.Offset, 
            cancellationToken);

        var result = orders.Select(order => new OrderResponseDto
        {
            Id = order.Id,
            userId = order.userId,
            TotalAmount = order.TotalAmount,
            status = order.status,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
            orderItems = order.orderItems.Select(item => new OrderItemResponseDto
            {
                Id = item.Id,
                orderId = item.orderId,
                productId = item.productId,
                ProductName = item.ProductName,
                Price = item.Price,
                Quantity = item.Quantity
            }).ToList()
        }).ToList();

        await _cache.SetDataAsync(
            cacheKey,
            result,
            TimeSpan.FromMinutes(5)
        );

        _logger.LogInformation("Successfull response of orders");

        return result;
    }

    public async Task<OrderResponseDto> GetOrderAdminAsync(
        Guid orderId, 
        CancellationToken cancellationToken = default)
    {
        var cacheKey = GetOrderCacheKey(orderId);

        var cachedOrder = await _cache.GetDataAsync<OrderResponseDto>(cacheKey, cancellationToken);

        if (cachedOrder is not null)
        {
            _logger.LogInformation("Order retrieved from redis cache: {orderId}", orderId);
            return cachedOrder;
        }

        var order = await _orderRepository.GetOrderWithItemsById(orderId, cancellationToken);

        if (order is null)
        {
            _logger.LogInformation("Order not found by id: {orderId}", orderId);
            throw new NotFoundException("Order not found");
        }

        var result = new OrderResponseDto
        {
            Id = order.Id,
            userId = order.userId,
            TotalAmount = order.TotalAmount,
            status = order.status,
            CreatedAt = order.CreatedAt,
            UpdatedAt = order.UpdatedAt,
            orderItems = order.orderItems.Select(item => new OrderItemResponseDto
            {
                Id = item.Id,
                orderId = item.orderId,
                productId = item.productId,
                ProductName = item.ProductName,
                Price = item.Price,
                Quantity = item.Quantity
            }).ToList()
        };

        await _cache.SetDataAsync(
            cacheKey,
            result,
            TimeSpan.FromMinutes(5),
            cancellationToken
        );

        return result;
    }
}