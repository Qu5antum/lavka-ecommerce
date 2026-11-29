using Moq;
using Microsoft.Extensions.Logging;

using App.Repositories;
using App.Services;
using App.Transactions;
using App.Services.Caching;
using App.Models;
using App.Exceptions;
using App.DTOs;
using App.Enum;
using System.Data.Common;
using FluentAssertions.Specialized;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;


public class OrderServiceTests
{
    private readonly Mock<IOrderRepository> _orderRepositoryMock;
    private readonly Mock<IOrderItemRepository> _orderItemRepositoryMock;
    private readonly Mock<ICartRepository> _cartRepositoryMock;
    private readonly Mock<IProductRepository> _productRepositoryMock;
    private readonly Mock<ISellerProfileRepository> _sellerProfileRepositoryMock;
    private readonly Mock<INotificationRepository> _notificationRepositoryMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IRedisCacheService> _cacheMock; 
    private readonly Mock<ILogger<OrderService>> _loggerMock;
    private readonly Mock<IHelperService> _helper;
    private readonly OrderService _orderService;

    public OrderServiceTests()
    {
        _orderRepositoryMock = new Mock<IOrderRepository>();
        _orderItemRepositoryMock = new Mock<IOrderItemRepository>();
        _cartRepositoryMock = new Mock<ICartRepository>();
        _productRepositoryMock = new Mock<IProductRepository>();
        _sellerProfileRepositoryMock = new Mock<ISellerProfileRepository>();
        _notificationRepositoryMock = new Mock<INotificationRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _cacheMock = new Mock<IRedisCacheService>();
        _loggerMock = new Mock<ILogger<OrderService>>();
        _helper = new Mock<IHelperService>();

        _orderService = new OrderService(
            _orderRepositoryMock.Object,
            _orderItemRepositoryMock.Object,
            _cartRepositoryMock.Object,
            _productRepositoryMock.Object,
            _sellerProfileRepositoryMock.Object,
            _notificationRepositoryMock.Object,
            _loggerMock.Object,
            _helper.Object,
            _unitOfWorkMock.Object,
            _cacheMock.Object
        );
    }

    [Fact]
    public async Task CreateOrder_SuccessfullResponse_CreatingOrder()
    {
        var Id = Guid.NewGuid();
        var sellerId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser();
        var testProducts = new List<Product>
        {
            ProductTestHelper.CreateTestProduct(SellerProfileId: sellerId, Name: "TestProductName1", Price: 20),
            ProductTestHelper.CreateTestProduct(SellerProfileId: sellerId, Name: "TestProductName2", Price: 30)
        };

        var testCartWithItems = new Cart
        {
            Id = Id,
            UserId = testUser.Id,

            Items = new List<CartItem>
            {
                new CartItem
                {
                    CartId = Id,
                    ProductId = testProducts[0].Id,
                    Quantity = 5
                },
                new CartItem
                {
                    CartId = Id,
                    ProductId = testProducts[1].Id,
                    Quantity = 3
                }
            }
        };

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _cartRepositoryMock.Setup(r => r.GetCartWithItemsByUserIdAsync(testUser.Id))
            .ReturnsAsync(testCartWithItems);

        _productRepositoryMock.Setup(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()))
            .ReturnsAsync(testProducts);

        _sellerProfileRepositoryMock.Setup(r => r.GetUserIdBySellerProfileId(sellerId))
            .ReturnsAsync(sellerId);

        var result = await _orderService.CreateOrderAsync(testUser.Id);

        result.Should().NotBeNull();
        result.userId.Should().Be(testUser.Id);
        result.TotalAmount.Should().Be(190);
        result.orderItems.Should().HaveCount(2);

        _orderRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Order>()), Times.Once);

        _cartRepositoryMock.Verify(r => r.ClearCartAsync(It.IsAny<Guid>()), Times.Once);

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == testUser.Id)), Times.Once);
        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == sellerId)), Times.Once);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Once);

        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Exactly(16));
    }

    [Fact]
    public async Task CreateOrder_IfCartNotFound_ThrowsNotFoundException()
    {
        var testUser = AuthTestHelper.CreateTestUser();

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _cartRepositoryMock.Setup(r => r.GetCartWithItemsByUserIdAsync(testUser.Id))
            .ReturnsAsync((Cart?)null);

        Func<Task> action = async () => await _orderService.CreateOrderAsync(testUser.Id);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Cart not found");

        _orderRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Order>()), Times.Never);

        _cartRepositoryMock.Verify(r => r.ClearCartAsync(It.IsAny<Guid>()), Times.Never);

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == testUser.Id)), Times.Never);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);

        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CreateOrder_IfCartIsEmpty_ThrowsBadRequestException()
    {
        var testUser = AuthTestHelper.CreateTestUser();

        var testCart = CartTestHelper.CreateTestHelper(UserId: testUser.Id);

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _cartRepositoryMock.Setup(r => r.GetCartWithItemsByUserIdAsync(testUser.Id))
            .ReturnsAsync(testCart);

        Func<Task> action = async () => await _orderService.CreateOrderAsync(testUser.Id);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Cart can't be empty");

        _orderRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Order>()), Times.Never);

        _cartRepositoryMock.Verify(r => r.ClearCartAsync(It.IsAny<Guid>()), Times.Never);

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == testUser.Id)), Times.Never);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);

        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Never);    
    }

    [Fact]
    public async Task CreateOrder_WhenStockNotEnough_ThrowsBadRequestException()
    {
        var Id = Guid.NewGuid();
        var sellerId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser();
        var testProducts = new List<Product>
        {
            ProductTestHelper.CreateTestProduct(SellerProfileId: sellerId, Name: "TestProductName1", Price: 20, Stock: 4),
            ProductTestHelper.CreateTestProduct(SellerProfileId: sellerId, Name: "TestProductName2", Price: 30, Stock: 10)
        };

        var testCartWithItems = new Cart
        {
            Id = Id,
            UserId = testUser.Id,

            Items = new List<CartItem>
            {
                new CartItem
                {
                    CartId = Id,
                    ProductId = testProducts[0].Id,
                    Quantity = 5
                },
                new CartItem
                {
                    CartId = Id,
                    ProductId = testProducts[1].Id,
                    Quantity = 3
                }
            }
        };

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _cartRepositoryMock.Setup(r => r.GetCartWithItemsByUserIdAsync(testUser.Id))
            .ReturnsAsync(testCartWithItems);

        _productRepositoryMock.Setup(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()))
            .ReturnsAsync(testProducts);

        _sellerProfileRepositoryMock.Setup(r => r.GetUserIdBySellerProfileId(sellerId))
            .ReturnsAsync(sellerId);
        
        Func<Task> action = async () => await _orderService.CreateOrderAsync(testUser.Id);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage($"Not enough stock for product {testProducts[0].Name}. Available: {testProducts[0].Stock}, requested: {testCartWithItems.Items[0].Quantity}");

        _orderRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Order>()), Times.Never);

        _cartRepositoryMock.Verify(r => r.ClearCartAsync(It.IsAny<Guid>()), Times.Never);

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == testUser.Id)), Times.Never);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);

        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Never); 
    }

    [Fact]
    public async Task GetOrdersByUserIdAsync_WhenDataIsInCache_ReturnsCachedOrdersWithoutHittingRepository()
    {
        var userId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var filterRequest = new FilterRequest 
        { 
            FromDate = new DateTime(2026, 1, 1), 
            ToDate = new DateTime(2026, 1, 10), 
            Limit = 20, 
            Offset = 0 
        };

        var expectedCacheKey = $"orders:{userId}:from={filterRequest.FromDate?.Ticks}:to={filterRequest.ToDate?.Ticks}:limit=20:offset=0";

        var cachedOrders = new List<OrderResponseDto>
        {
            new OrderResponseDto
            {
                Id = Guid.NewGuid(),
                userId = userId,
                TotalAmount = 500,
                status = OrderStatus.Pending,
                CreatedAt = DateTime.UtcNow,
                orderItems = new List<OrderItemResponseDto>
                {
                    new OrderItemResponseDto
                    {
                        Id = Guid.NewGuid(),
                        productId = Guid.NewGuid(),
                        ProductName = "TestProductName",
                        Price = 500,
                        Quantity = 5
                    }
                }
            }
        };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _cacheMock.Setup(c => c.GetDataAsync<List<OrderResponseDto>>(expectedCacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedOrders);

        var result = await _orderService.GetOrdersByUserIdAsync(userId, filterRequest);

        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(cachedOrders);

        _helper.Verify(h => h.GetUserOr404(userId), Times.Once);
        _orderRepositoryMock.Verify(r => r.GetOrdersByUserIdAsync(
            It.IsAny<Guid>(), 
            It.IsAny<DateTime?>(), 
            It.IsAny<DateTime?>(), 
            It.IsAny<int>(), 
            It.IsAny<int>(), 
            It.IsAny<CancellationToken>()), Times.Never);
        
        _cacheMock.Verify(c => c.SetDataAsync(
            It.IsAny<string>(), 
            It.IsAny<List<OrderResponseDto>>(), 
            It.IsAny<TimeSpan?>(), 
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetOrdersByUserIdAsync_WhenCacheMiss_NormalizesParamsFetchesFromRepositoryAndCaches()
    {
        var userId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);

        var rawFromDate = new DateTime(2026, 10, 1, 12, 34, 56);
        var rawToDate = new DateTime(2026, 10, 20, 15, 43, 21);
        var normalizedFrom = new DateTime(2026, 10, 1, 12, 35, 0);
        var normalizedTo = new DateTime(2026, 10, 20, 15, 45, 0);

        var filterRequest = new FilterRequest
        {
            FromDate = rawFromDate,
            ToDate = rawToDate,
            Limit = 100,
            Offset = 10
        };

        var expectedCacheKey = $"orders:{userId}:from={rawFromDate.Ticks}:to={rawToDate.Ticks}:limit=100:offset=10";

        var orderId = Guid.NewGuid();
        IEnumerable<OrderResponseDto> repoOrders = new List<OrderResponseDto>
        {
            new OrderResponseDto
            {
                Id = orderId,
                userId = userId,
                TotalAmount = 2500,
                status = OrderStatus.Paid,
                CreatedAt = DateTime.UtcNow,
                orderItems = new List<OrderItemResponseDto>
                {
                    new OrderItemResponseDto
                    {
                        Id = Guid.NewGuid(),
                        productId = Guid.NewGuid(),
                        ProductName = "Laptop",
                        Price = 500,
                        Quantity = 5
                    }
                }
            }
        };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.DateTimeRoundToMinutes(rawFromDate, 5))
            .Returns(normalizedFrom);

        _helper.Setup(h => h.DateTimeRoundToMinutes(rawToDate, 5))
            .Returns(normalizedTo);

        _helper.Setup(h => h.ClampLimit(100))
            .Returns(50);

        _cacheMock.Setup(c => c.GetDataAsync<List<OrderResponseDto>>(expectedCacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync((List<OrderResponseDto>?)null);

        _orderRepositoryMock.Setup(r => r.GetOrdersByUserIdAsync(
                userId,
                normalizedFrom,
                normalizedTo,
                50,
                10,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(repoOrders);

        var result = await _orderService.GetOrdersByUserIdAsync(userId, filterRequest);

        result.Should().NotBeNull();
        result.Should().HaveCount(1);
        result.First().Id.Should().Be(orderId);
        result.First().TotalAmount.Should().Be(2500);
        result.First().orderItems.Should().HaveCount(1);
        result.First().orderItems.First().ProductName.Should().Be("Laptop");

        _orderRepositoryMock.Verify(r => r.GetOrdersByUserIdAsync(
            userId,
            normalizedFrom,
            normalizedTo,
            50,
            10,
            It.IsAny<CancellationToken>()), Times.Once);

        _cacheMock.Verify(c => c.SetDataAsync(
            expectedCacheKey,
            It.Is<List<OrderResponseDto>>(list => list.Count == 1),
            TimeSpan.FromMinutes(5),
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }

    [Fact]
    public async Task CancelOrder_SuccessfullResponse_ReturnsTrue()
    {
        var sellerProfileId = Guid.NewGuid();
        var sellerUserId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser();

        var testProduct = ProductTestHelper.CreateTestProduct(
            SellerProfileId: sellerProfileId,
            Stock: 10
        );
        var testProducts = new List<Product> { testProduct };

        var testOrder = OrderTestHelper.CreateTestOrder(userId: testUser.Id);

        var testOrderItem = OrderItemTestHelper.CreateTestOrderItem(
            orderId: testOrder.Id,
            productId: testProduct.Id,
            ProductName: testProduct.Name,
            Price: testProduct.Price,
            Quantity: 2
        );

        testOrder.orderItems = new List<OrderItem> { testOrderItem };

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(testOrder.Id))
            .ReturnsAsync(testOrder);

        _productRepositoryMock.Setup(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()))
            .ReturnsAsync(testProducts);

        _sellerProfileRepositoryMock.Setup(r => r.GetUserIdBySellerProfileId(sellerProfileId))
            .ReturnsAsync(sellerUserId);

        var result = await _orderService.CancelOrderAsync(testUser.Id, testOrder.Id);

        result.Should().BeTrue();
        testOrder.status.Should().Be(OrderStatus.Cancelled);
        testProduct.Stock.Should().Be(12); 

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Notification>()), Times.Exactly(2));

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Once);

        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Exactly(7));
    }

    [Fact]
    public async Task CancelOrder_WhenOrderNotFound_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(orderId))
            .ReturnsAsync((Order?)null);

        Func<Task> action = async () => await _orderService.CancelOrderAsync(userId, orderId);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Order not found");

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task CancelOrder_WhenOrderDoesNotBelongToUser_ThrowsBadRequestException()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var foreignOrder = OrderTestHelper.CreateTestOrder(Id: orderId, userId: otherUserId);

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(orderId))
            .ReturnsAsync(foreignOrder);

        Func<Task> action = async () => await _orderService.CancelOrderAsync(userId, orderId);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Order does not belong to user");

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
    }

    [Fact]
    public async Task CancelOrder_WhenStatusIsGreaterThanPaid_ThrowsBadRequestException()
    {
        var userId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        
        var testOrder = OrderTestHelper.CreateTestOrder(userId: userId, status: OrderStatus.Shipped);

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(testOrder.Id))
            .ReturnsAsync(testOrder);

        Func<Task> action = async () => await _orderService.CancelOrderAsync(userId, testOrder.Id);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Orders cannot be cancelled before the Paid stage.");

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
    }

    [Fact]
    public async Task CancelOrder_WhenSomeProductsAreMissing_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testOrder = OrderTestHelper.CreateTestOrder(userId: userId, status: OrderStatus.Paid);

        var item1 = OrderItemTestHelper.CreateTestOrderItem(orderId: testOrder.Id);
        var item2 = OrderItemTestHelper.CreateTestOrderItem(orderId: testOrder.Id);
        testOrder.orderItems = new List<OrderItem> { item1, item2 };

        var dbProducts = new List<Product> { ProductTestHelper.CreateTestProduct(Id: item1.productId) };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(testOrder.Id))
            .ReturnsAsync(testOrder);

        _productRepositoryMock.Setup(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()))
            .ReturnsAsync(dbProducts);

        Func<Task> action = async () => await _orderService.CancelOrderAsync(userId, testOrder.Id);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Some products are missing");

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Never);
    }

    [Fact]
    public async Task CancelOrder_WhenSellerUserIdNotFound_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        var sellerProfileId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testProduct = ProductTestHelper.CreateTestProduct(SellerProfileId: sellerProfileId);
        var testOrder = OrderTestHelper.CreateTestOrder(userId: userId, status: OrderStatus.Pending);
        var item = OrderItemTestHelper.CreateTestOrderItem(orderId: testOrder.Id, productId: testProduct.Id);
        
        testOrder.orderItems = new List<OrderItem> { item };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(testOrder.Id))
            .ReturnsAsync(testOrder);

        _productRepositoryMock.Setup(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()))
            .ReturnsAsync(new List<Product> { testProduct });

        _sellerProfileRepositoryMock.Setup(r => r.GetUserIdBySellerProfileId(sellerProfileId))
            .ReturnsAsync(Guid.Empty);

        Func<Task> action = async () => await _orderService.CancelOrderAsync(userId, testOrder.Id);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("User not found by seller");

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Never);
    }

    [Fact]
    public async Task CancelOrder_WhenDbUpdateExceptionOccurs_RollsBackAndThrowsDatabaseException()
    {
        var userId = Guid.NewGuid();
        var sellerProfileId = Guid.NewGuid();
        var sellerUserId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testProduct = ProductTestHelper.CreateTestProduct(SellerProfileId: sellerProfileId);
        var testOrder = OrderTestHelper.CreateTestOrder(userId: userId, status: OrderStatus.Paid);
        var item = OrderItemTestHelper.CreateTestOrderItem(orderId: testOrder.Id, productId: testProduct.Id);

        testOrder.orderItems = new List<OrderItem> { item };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(testOrder.Id))
            .ReturnsAsync(testOrder);

        _productRepositoryMock.Setup(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()))
            .ReturnsAsync(new List<Product> { testProduct });

        _sellerProfileRepositoryMock.Setup(r => r.GetUserIdBySellerProfileId(sellerProfileId))
            .ReturnsAsync(sellerUserId);

        _unitOfWorkMock.Setup(u => u.SaveChangesAsync())
            .ThrowsAsync(new DbUpdateException("Database error", new Exception()));

        Func<Task> action = async () => await _orderService.CancelOrderAsync(userId, testOrder.Id);

        await action.Should().ThrowAsync<DatabaseException>()
            .WithMessage("Could not cancel the order to the database.");

        _unitOfWorkMock.Verify(u => u.RollbackAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);
    }

    [Fact]
    public async Task GetOrdersOfSellerAsync_WhenDataIsInCache_ReturnsCachedOrdersWithoutHittingRepository()
    {
        var userId = Guid.NewGuid();

        var testSeller = SellerProfileTestHelper.CreateTestSellerProfile(userId: userId);

        var cachedOrders = new List<OrderResponseWithOutItemsDto>
        {
            new OrderResponseWithOutItemsDto
            {
                Id = Guid.NewGuid(),
                userId = Guid.NewGuid(),
                TotalAmount = 750,
                status = OrderStatus.Paid,
                CreatedAt = DateTime.UtcNow
            }
        };

        _sellerProfileRepositoryMock.Setup(r => r.GetSellerProfileByUserIdAsync(userId))
            .ReturnsAsync(testSeller);

        _cacheMock.Setup(c => c.GetDataAsync<List<OrderResponseWithOutItemsDto>>($"orderSeller:{userId}"))
            .ReturnsAsync(cachedOrders);

        var result = await _orderService.GetOrdersOfSellerAsync(userId, 50, 0);

        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(cachedOrders);

        _sellerProfileRepositoryMock.Verify(r => r.GetSellerProfileByUserIdAsync(userId), Times.Once);
        _orderRepositoryMock.Verify(r => r.GetOrdersOfSellerAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<List<OrderResponseWithOutItemsDto>>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task GetOrdersOfSellerAsync_WhenCacheMiss_FetchesFromRepositoryMapsAndCaches()
    {
        var userId = Guid.NewGuid();

        var testSeller = SellerProfileTestHelper.CreateTestSellerProfile(userId: userId);
        var testOrder = OrderTestHelper.CreateTestOrder(TotalAmount: 1200, status: OrderStatus.Shipped);
        var dbOrders = new List<OrderResponseWithOutItemsDto>
        {
            new OrderResponseWithOutItemsDto
            {
                Id = testOrder.Id,
                userId = testOrder.userId,
                TotalAmount = testOrder.TotalAmount,
                status = testOrder.status,
                CreatedAt = testOrder.CreatedAt,
                UpdatedAt = testOrder.UpdatedAt
            }
        };

        _sellerProfileRepositoryMock.Setup(r => r.GetSellerProfileByUserIdAsync(userId))
            .ReturnsAsync(testSeller);

        _cacheMock.Setup(c => c.GetDataAsync<List<OrderResponseWithOutItemsDto>>($"orderSeller:{userId}"))
            .ReturnsAsync((List<OrderResponseWithOutItemsDto>?)null);

        _orderRepositoryMock.Setup(r => r.GetOrdersOfSellerAsync(testSeller.Id))
            .ReturnsAsync(dbOrders);

        var result = await _orderService.GetOrdersOfSellerAsync(userId);

        result.Should().NotBeNull();
        result.Should().HaveCount(1);
        
        var dto = result.First();
        dto.Id.Should().Be(testOrder.Id);
        dto.userId.Should().Be(testOrder.userId);
        dto.TotalAmount.Should().Be(1200);
        dto.status.Should().Be(OrderStatus.Shipped);

        _sellerProfileRepositoryMock.Verify(r => r.GetSellerProfileByUserIdAsync(userId), Times.Once);
        _orderRepositoryMock.Verify(r => r.GetOrdersOfSellerAsync(testSeller.Id), Times.Once);

        _cacheMock.Verify(c => c.SetDataAsync(
            $"orderSeller:{userId}",
            It.Is<List<OrderResponseWithOutItemsDto>>(list => list.Count == 1 && list[0].Id == testOrder.Id),
            TimeSpan.FromMinutes(5)
        ), Times.Once);
    }

    [Fact]
    public async Task GetOrdersOfSellerAsync_WhenSellerNotFound_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();

        _sellerProfileRepositoryMock.Setup(r => r.GetSellerProfileByUserIdAsync(userId))
            .ReturnsAsync((SellerProfile?)null);

        Func<Task> action = async () => await _orderService.GetOrdersOfSellerAsync(userId, 50, 0);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Seller not found by user");

        _orderRepositoryMock.Verify(r => r.GetOrdersOfSellerAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        _cacheMock.Verify(c => c.GetDataAsync<List<OrderResponseWithOutItemsDto>>(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task GetOrderOfSellerWithItemAndUserAsync_WhenDataIsInCache_ReturnsCachedOrderWithoutHittingRepositories()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);

        var cachedOrder = new OrderResponseWithItemsAndUser
        {
            Id = orderId,
            TotalAmount = 1500,
            status = OrderStatus.Paid,
            CreatedAt = DateTime.UtcNow,
            User = new UserPreviewResponseDto
            {
                Id = Guid.NewGuid(),
                UserName = "customer1",
                Email = "customer@example.com"
            },
            orderItems = new List<OrderItemResponseDto>
            {
                new OrderItemResponseDto
                {
                    Id = Guid.NewGuid(),
                    orderId = orderId,
                    productId = Guid.NewGuid(),
                    ProductName = "Seller Product",
                    Price = 1500,
                    Quantity = 1,
                    CreatedAt = DateTime.UtcNow
                }
            }
        };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _cacheMock.Setup(c => c.GetDataAsync<OrderResponseWithItemsAndUser>($"orderSeller:{orderId}:user:{userId}"))
            .ReturnsAsync(cachedOrder);

        var result = await _orderService.GetOrderOfSellerWithItemAndUserAsync(userId, orderId);

        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(cachedOrder);

        _helper.Verify(h => h.GetUserOr404(userId), Times.Once);
        _sellerProfileRepositoryMock.Verify(r => r.GetSellerProfileByUserIdAsync(It.IsAny<Guid>()), Times.Never);
        _orderRepositoryMock.Verify(r => r.GetOrderOfSellerAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<OrderResponseWithItemsAndUser>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task GetOrderOfSellerWithItemAndUserAsync_WhenCacheMissAndSellerExists_FetchesFromRepositoryAndCaches()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testSeller = SellerProfileTestHelper.CreateTestSellerProfile(userId: userId);
        
        var expectedOrderDto = new OrderResponseWithItemsAndUser
        {
            Id = orderId,
            TotalAmount = 3000,
            status = OrderStatus.Processing,
            CreatedAt = DateTime.UtcNow,
            User = new UserPreviewResponseDto
            {
                Id = Guid.NewGuid(),
                UserName = "johndoe",
                Email = "john@example.com"
            },
            orderItems = new List<OrderItemResponseDto>
            {
                new OrderItemResponseDto
                {
                    Id = Guid.NewGuid(),
                    orderId = orderId,
                    productId = Guid.NewGuid(),
                    ProductName = "Gaming Laptop",
                    Price = 1500,
                    Quantity = 2,
                    CreatedAt = DateTime.UtcNow
                }
            }
        };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _cacheMock.Setup(c => c.GetDataAsync<OrderResponseWithItemsAndUser>($"orderSeller:{orderId}:user:{userId}"))
            .ReturnsAsync((OrderResponseWithItemsAndUser?)null);

        _sellerProfileRepositoryMock.Setup(r => r.GetSellerProfileByUserIdAsync(userId))
            .ReturnsAsync(testSeller);

        _orderRepositoryMock.Setup(r => r.GetOrderOfSellerAsync(testSeller.Id, orderId))
            .ReturnsAsync(expectedOrderDto);

        var result = await _orderService.GetOrderOfSellerWithItemAndUserAsync(userId, orderId);

        result.Should().NotBeNull();
        result.Id.Should().Be(orderId);
        result.TotalAmount.Should().Be(3000);
        result.User.Should().NotBeNull();
        result.User!.UserName.Should().Be("johndoe");
        result.orderItems.Should().HaveCount(1);
        result.orderItems.First().ProductName.Should().Be("Gaming Laptop");

        _sellerProfileRepositoryMock.Verify(r => r.GetSellerProfileByUserIdAsync(userId), Times.Once);
        _orderRepositoryMock.Verify(r => r.GetOrderOfSellerAsync(testSeller.Id, orderId), Times.Once);

        _cacheMock.Verify(c => c.SetDataAsync(
            $"orderSeller:{orderId}:user:{userId}",
            expectedOrderDto,
            TimeSpan.FromMinutes(5)
        ), Times.Once);
    }

    [Fact]
    public async Task GetOrderOfSellerWithItemAndUserAsync_WhenSellerNotFound_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _cacheMock.Setup(c => c.GetDataAsync<OrderResponseWithItemsAndUser>($"orderSeller:{orderId}:user:{userId}"))
            .ReturnsAsync((OrderResponseWithItemsAndUser?)null);

        _sellerProfileRepositoryMock.Setup(r => r.GetSellerProfileByUserIdAsync(userId))
            .ReturnsAsync((SellerProfile?)null);

        Func<Task> action = async () => await _orderService.GetOrderOfSellerWithItemAndUserAsync(userId, orderId);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Seller not found");

        _orderRepositoryMock.Verify(r => r.GetOrderOfSellerAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<OrderResponseWithItemsAndUser>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task GetOrderOfSellerWithItemAndUserAsync_WhenOrderNotFound_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testSeller = SellerProfileTestHelper.CreateTestSellerProfile(userId: userId);

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _cacheMock.Setup(c => c.GetDataAsync<OrderResponseWithItemsAndUser>($"orderSeller:{orderId}:user:{userId}"))
            .ReturnsAsync((OrderResponseWithItemsAndUser?)null);

        _sellerProfileRepositoryMock.Setup(r => r.GetSellerProfileByUserIdAsync(userId))
            .ReturnsAsync(testSeller);

        _orderRepositoryMock.Setup(r => r.GetOrderOfSellerAsync(testSeller.Id, orderId))
            .ReturnsAsync((OrderResponseWithItemsAndUser?)null);

        Func<Task> action = async () => await _orderService.GetOrderOfSellerWithItemAndUserAsync(userId, orderId);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Order not found");

        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<OrderResponseWithItemsAndUser>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_SuccessfullResponse_ReturnsOk()
    {
        var sellerUserId = Guid.NewGuid();
        var sellerProfileId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser();

        var testProducts = new List<Product>
        {
            ProductTestHelper.CreateTestProduct(SellerProfileId: sellerProfileId),
            ProductTestHelper.CreateTestProduct(SellerProfileId: sellerProfileId)
        };

        var testOrder = OrderTestHelper.CreateTestOrder(userId: testUser.Id, status: OrderStatus.Paid);

        var testOrderItems = new List<OrderItem>
        {
            OrderItemTestHelper.CreateTestOrderItem(orderId: testOrder.Id, productId: testProducts[0].Id),
            OrderItemTestHelper.CreateTestOrderItem(orderId: testOrder.Id, productId: testProducts[1].Id)
        };

        testOrder.orderItems = testOrderItems;

        var updateOrderStatusDto = new UpdateOrderStatusDto
        {
            Status = OrderStatus.Processing
        };

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(testOrder.Id))
            .ReturnsAsync(testOrder);
        
        _productRepositoryMock.Setup(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()))
            .ReturnsAsync(testProducts);

        _sellerProfileRepositoryMock.Setup(r => r.GetUserIdBySellerProfileId(sellerProfileId))
            .ReturnsAsync(sellerUserId);

        var result = await _orderService.UpdateOrderStatusAsync(testOrder.Id, updateOrderStatusDto);

        result.Should().BeTrue();
        testOrder.status.Should().Be(OrderStatus.Processing);

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == testUser.Id)), Times.Once);
        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == sellerUserId)), Times.Once);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Once);
    }

    [Fact]
    public async Task UpdateOrderStatus_IfOrderNotNotFound_ThrowsNotFoundException()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();

        var updateOrderStatusDto = new UpdateOrderStatusDto
        {
            Status = OrderStatus.Processing
        };

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(orderId))
            .ReturnsAsync((Order?)null);

        Func<Task> action = async () => await _orderService.UpdateOrderStatusAsync(orderId, updateOrderStatusDto);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Order not found");

        _productRepositoryMock.Verify(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()), Times.Never);
        _sellerProfileRepositoryMock.Verify(r => r.GetUserIdBySellerProfileId(It.IsAny<Guid>()), Times.Never);
        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Notification>()), Times.Never);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);

        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_WhenInvalidStateTransition_ThrowsBadRequestException()
    {
        var userId = Guid.NewGuid();

        var testOrder = OrderTestHelper.CreateTestOrder(
            userId: userId,
            status: OrderStatus.Delivered
        );

        var updateOrderStatusDto = new UpdateOrderStatusDto
        {
            Status = OrderStatus.Processing
        };

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(testOrder.Id))
            .ReturnsAsync(testOrder);

        Func<Task> action = async () => await _orderService.UpdateOrderStatusAsync(testOrder.Id, updateOrderStatusDto);

        await action.Should().ThrowAsync<BadRequestException>();

        _productRepositoryMock.Verify(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()), Times.Never);
        _sellerProfileRepositoryMock.Verify(r => r.GetUserIdBySellerProfileId(It.IsAny<Guid>()), Times.Never);
        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Notification>()), Times.Never);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);

        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task UpdateOrderStatus_IfOrderStatusCancel_ProductStockReturning()
    {
        var sellerUserId = Guid.NewGuid();
        var sellerProfileId = Guid.NewGuid();
        var testUser = AuthTestHelper.CreateTestUser();

        var testProducts = new List<Product>
        {
            ProductTestHelper.CreateTestProduct(SellerProfileId: sellerProfileId),
            ProductTestHelper.CreateTestProduct(SellerProfileId: sellerProfileId)
        };

        var testOrder = OrderTestHelper.CreateTestOrder(userId: testUser.Id, status: OrderStatus.Paid);

        var testOrderItems = new List<OrderItem>
        {
            OrderItemTestHelper.CreateTestOrderItem(orderId: testOrder.Id, productId: testProducts[0].Id),
            OrderItemTestHelper.CreateTestOrderItem(orderId: testOrder.Id, productId: testProducts[1].Id)
        };

        testOrder.orderItems = testOrderItems;

        var updateOrderStatusDto = new UpdateOrderStatusDto
        {
            Status = OrderStatus.Cancelled
        };

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(testOrder.Id))
            .ReturnsAsync(testOrder);
        
        _productRepositoryMock.Setup(r => r.GetObjectsByMultipleIdsAsync(It.IsAny<List<Guid>>()))
            .ReturnsAsync(testProducts);

        _sellerProfileRepositoryMock.Setup(r => r.GetUserIdBySellerProfileId(sellerProfileId))
            .ReturnsAsync(sellerUserId);

        var result = await _orderService.UpdateOrderStatusAsync(testOrder.Id, updateOrderStatusDto);

        result.Should().BeTrue();
        testOrder.status.Should().Be(OrderStatus.Cancelled);

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == testUser.Id)), Times.Once);
        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.Is<Notification>(n => n.UserId == sellerUserId)), Times.Once);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Once);

        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>()), Times.Exactly(15));
    }

    [Fact]
    public async Task GetOrdersForAdminAsync_WhenDataIsInCache_ReturnsCachedOrdersWithoutHittingRepository()
    {
        var status = OrderStatus.Paid;

        var cachedOrders = new List<OrderResponseDto>
        {
            new OrderResponseDto
            {
                Id = Guid.NewGuid(),
                userId = Guid.NewGuid(),
                TotalAmount = 1500,
                status = OrderStatus.Paid,
                CreatedAt = DateTime.UtcNow,
                orderItems = new List<OrderItemResponseDto>
                {
                    new OrderItemResponseDto
                    {
                        Id = Guid.NewGuid(),
                        productId = Guid.NewGuid(),
                        ProductName = "Test Product",
                        Price = 1500,
                        Quantity = 1
                    }
                }
            }
        };

        _cacheMock.Setup(c => c.GetDataAsync<List<OrderResponseDto>>($"orders:{status}"))
            .ReturnsAsync(cachedOrders);

        var result = await _orderService.GetOrdersForAdminAsync(status);

        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(cachedOrders);

        _orderRepositoryMock.Verify(r => r.GetOrdersWithStatus(It.IsAny<OrderStatus?>(), It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<List<OrderResponseDto>>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task GetOrdersForAdminAsync_WhenCacheMiss_FetchesFromRepositoryAndCaches()
    {
        var cachedOrders = new List<OrderResponseDto>
        {
            new OrderResponseDto
            {
                Id = Guid.NewGuid(),
                userId = Guid.NewGuid(),
                TotalAmount = 1500,
                status = OrderStatus.Paid,
                CreatedAt = DateTime.UtcNow,
                orderItems = new List<OrderItemResponseDto>
                {
                    new OrderItemResponseDto
                    {
                        Id = Guid.NewGuid(),
                        productId = Guid.NewGuid(),
                        ProductName = "Test Product",
                        Price = 1500,
                        Quantity = 1
                    }
                }
            }
        };

        _cacheMock.Setup(c => c.GetDataAsync<List<OrderResponseDto>>("orders:all"))
            .ReturnsAsync((List<OrderResponseDto>?)null);

        _orderRepositoryMock.Setup(r => r.GetOrdersWithStatus())
            .ReturnsAsync(cachedOrders);

        var result = await _orderService.GetOrdersForAdminAsync();

        result.Should().NotBeNull();
        result.Should().HaveCount(1);
        result.First().TotalAmount.Should().Be(1500);
        result.First().orderItems.First().ProductName.Should().Be("Test Product");

        _orderRepositoryMock.Verify(r => r.GetOrdersWithStatus(), Times.Once);

        _cacheMock.Verify(c => c.SetDataAsync(
            "orders:all",
            It.Is<List<OrderResponseDto>>(list => list.Count == 1),
            TimeSpan.FromMinutes(5)
        ), Times.Once);
    }

    [Fact]
    public async Task GetOrderAdminAsync_WhenDataIsInCache_ReturnsCachedOrderWithoutHittingRepository()
    {
        var orderId = Guid.NewGuid();

        var cachedOrder = new OrderResponseDto
        {
            Id = orderId,
            userId = Guid.NewGuid(),
            TotalAmount = 2500,
            status = OrderStatus.Paid,
            CreatedAt = DateTime.UtcNow,
            orderItems = new List<OrderItemResponseDto>
            {
                new OrderItemResponseDto
                {
                    Id = Guid.NewGuid(),
                    orderId = orderId,
                    productId = Guid.NewGuid(),
                    ProductName = "Test Product",
                    Price = 2500,
                    Quantity = 1
                }
            }
        };

        _cacheMock.Setup(c => c.GetDataAsync<OrderResponseDto>($"orders:{orderId}"))
            .ReturnsAsync(cachedOrder);

        var result = await _orderService.GetOrderAdminAsync(orderId);

        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(cachedOrder);

        _orderRepositoryMock.Verify(r => r.GetOrderWithItemsById(It.IsAny<Guid>()), Times.Never);
        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<OrderResponseDto>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task GetOrderAdminAsync_WhenCacheMissAndOrderExists_FetchesFromRepositoryMapsAndCaches()
    {
        var orderId = Guid.NewGuid();

        var dbOrder = OrderTestHelper.CreateTestOrder(
            Id: orderId,
            userId: Guid.NewGuid(),
            TotalAmount: 5000,
            status: OrderStatus.Processing
        );

        var dbOrderItem = OrderItemTestHelper.CreateTestOrderItem(
            orderId: orderId,
            ProductName: "Gaming Console",
            Price: 2500,
            Quantity: 2
        );
        dbOrder.orderItems = new List<OrderItem> { dbOrderItem };

        _cacheMock.Setup(c => c.GetDataAsync<OrderResponseDto>($"orders:{orderId}"))
            .ReturnsAsync((OrderResponseDto?)null);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(orderId))
            .ReturnsAsync(dbOrder);

        var result = await _orderService.GetOrderAdminAsync(orderId);

        result.Should().NotBeNull();
        result.Id.Should().Be(orderId);
        result.TotalAmount.Should().Be(5000);
        result.status.Should().Be(OrderStatus.Processing);
        result.orderItems.Should().HaveCount(1);
        result.orderItems.First().ProductName.Should().Be("Gaming Console");

        _orderRepositoryMock.Verify(r => r.GetOrderWithItemsById(orderId), Times.Once);

        _cacheMock.Verify(c => c.SetDataAsync(
            $"orders:{orderId}",
            It.Is<OrderResponseDto>(dto => dto.Id == orderId && dto.TotalAmount == 5000),
            TimeSpan.FromMinutes(5)
        ), Times.Once);
    }

    [Fact]
    public async Task GetOrderAdminAsync_WhenOrderNotFound_ThrowsNotFoundException()
    {
        var orderId = Guid.NewGuid();

        _cacheMock.Setup(c => c.GetDataAsync<OrderResponseDto>($"orders:{orderId}"))
            .ReturnsAsync((OrderResponseDto?)null);

        _orderRepositoryMock.Setup(r => r.GetOrderWithItemsById(orderId))
            .ReturnsAsync((Order?)null);

        Func<Task> action = async () => await _orderService.GetOrderAdminAsync(orderId);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Order not found");

        _orderRepositoryMock.Verify(r => r.GetOrderWithItemsById(orderId), Times.Once);
        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<OrderResponseDto>(), It.IsAny<TimeSpan>()), Times.Never);
    }
}