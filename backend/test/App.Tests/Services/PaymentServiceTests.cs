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
using Microsoft.EntityFrameworkCore;


public class PaymentServiceTests
{
    private readonly Mock<IPaymentRepository> _paymentRepositoryMock;
    private readonly Mock<INotificationRepository> _notificationRepositoryMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IRedisCacheService> _cacheMock; 
    private readonly Mock<ILogger<PaymentService>> _loggerMock;
    private readonly Mock<IHelperService> _helper;
    private readonly PaymentService _paymentService;

    public PaymentServiceTests()
    {
        _paymentRepositoryMock = new Mock<IPaymentRepository>();
        _notificationRepositoryMock = new Mock<INotificationRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _cacheMock = new Mock<IRedisCacheService>();
        _loggerMock = new Mock<ILogger<PaymentService>>();
        _helper = new Mock<IHelperService>();
        
        _paymentService = new PaymentService(
            _paymentRepositoryMock.Object,
            _notificationRepositoryMock.Object,
            _helper.Object,
            _loggerMock.Object,
            _unitOfWorkMock.Object,
            _cacheMock.Object
        );
    }

    [Fact]
    public async Task CreatePayment_SuccessfullResponseWithOrder()
    {
        var testUser = AuthTestHelper.CreateTestUser();
        var testOrder = OrderTestHelper.CreateTestOrder(userId: testUser.Id, status: OrderStatus.Pending, TotalAmount: 500);

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(testOrder.Id))
            .ReturnsAsync(testOrder);

        var result = await _paymentService.CreatePaymentAsync(testUser.Id, testOrder.Id);

        result.Should().NotBeNull();
        result.OrderId.Should().Be(testOrder.Id);
        result.Status.Should().Be(PaymentStatus.Pending);
        result.Amount.Should().Be(500);

        _paymentRepositoryMock.Verify(r => r.CreateAsync(
            It.Is<Payment>(p => p.OrderId == testOrder.Id && p.Amount == 500 && p.Status == PaymentStatus.Pending)
        ), Times.Once);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Once);

        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Once);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task CreatePayment_WhenOrderDoesNotBelongToUser_ThrowsBadRequestException()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var orderId = Guid.NewGuid();

        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var foreignOrder = OrderTestHelper.CreateTestOrder(Id: orderId, userId: otherUserId);

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(orderId))
            .ReturnsAsync(foreignOrder);

        Func<Task> action = async () => await _paymentService.CreatePaymentAsync(userId, orderId);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Order does not belong to user");

        _paymentRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Payment>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Never);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreatePayment_WhenOrderIsCancelled_ThrowsBadRequestException()
    {
        var testUser = AuthTestHelper.CreateTestUser();
        var testOrder = OrderTestHelper.CreateTestOrder(userId: testUser.Id, status: OrderStatus.Cancelled);

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(testOrder.Id))
            .ReturnsAsync(testOrder);

        Func<Task> action = async () => await _paymentService.CreatePaymentAsync(testUser.Id, testOrder.Id);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Can't pay for order, order cancelled");

        _paymentRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Payment>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Never);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreatePayment_WhenOrderAlreadyPaid_ThrowsBadRequestException()
    {
        var testUser = AuthTestHelper.CreateTestUser();
        var testOrder = OrderTestHelper.CreateTestOrder(userId: testUser.Id, status: OrderStatus.Paid);

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(testOrder.Id))
            .ReturnsAsync(testOrder);

        Func<Task> action = async () => await _paymentService.CreatePaymentAsync(testUser.Id, testOrder.Id);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Order already paid");

        _paymentRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Payment>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Never);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreatePayment_WhenDbUpdateExceptionOccurs_RollsBackAndThrowsDatabaseException()
    {
        var testUser = AuthTestHelper.CreateTestUser();
        var testOrder = OrderTestHelper.CreateTestOrder(userId: testUser.Id, status: OrderStatus.Pending);

        _helper.Setup(h => h.GetUserOr404(testUser.Id))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(testOrder.Id))
            .ReturnsAsync(testOrder);

        _unitOfWorkMock.Setup(u => u.SaveChangesAsync())
            .ThrowsAsync(new DbUpdateException("Database error", new Exception()));

        Func<Task> action = async () => await _paymentService.CreatePaymentAsync(testUser.Id, testOrder.Id);

        await action.Should().ThrowAsync<DatabaseException>()
            .WithMessage("Could not save the payment to the database.");

        _paymentRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Payment>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.RollbackAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);
        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Never);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPaymentAsync_WhenDataIsInCacheAndValid_ReturnsCachedPaymentWithoutHittingDatabase()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testOrder = OrderTestHelper.CreateTestOrder(Id: orderId, userId: userId);

        var cachedPaymentDto = new PaymentResponseDto
        {
            Id = paymentId,
            OrderId = orderId,
            Amount = 1500,
            Status = PaymentStatus.Succeeded,
            ProviderPaymentId = "mock_cache_123",
            CreatedAt = DateTime.UtcNow
        };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(orderId))
            .ReturnsAsync(testOrder);

        _cacheMock.Setup(c => c.GetDataAsync<PaymentResponseDto>($"payment:{paymentId}:order:{orderId}"))
            .ReturnsAsync(cachedPaymentDto);

        var result = await _paymentService.GetPaymentAsync(userId, orderId, paymentId);

        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(cachedPaymentDto);

        _helper.Verify(h => h.GetUserOr404(userId), Times.Once);
        _helper.Verify(h => h.GetOrderOr404(orderId), Times.Once);
        _helper.Verify(h => h.GetPaymentOr404(It.IsAny<Guid>()), Times.Never);
        
        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<PaymentResponseDto>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task GetPaymentAsync_WhenCacheMissAndValidData_FetchesFromDbCachesAndReturnsPayment()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testOrder = OrderTestHelper.CreateTestOrder(Id: orderId, userId: userId);
        var testPayment = PaymentTestHelper.CreateTestPayment(
            Id: paymentId, 
            OrderId: orderId, 
            Amount: 3000,
            paymentStatus: PaymentStatus.Pending
        );

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(orderId))
            .ReturnsAsync(testOrder);

        _cacheMock.Setup(c => c.GetDataAsync<PaymentResponseDto>($"payment:{paymentId}:order:{orderId}"))
            .ReturnsAsync((PaymentResponseDto?)null);

        _helper.Setup(h => h.GetPaymentOr404(paymentId))
            .ReturnsAsync(testPayment);

        var result = await _paymentService.GetPaymentAsync(userId, orderId, paymentId);

        result.Should().NotBeNull();
        result.Id.Should().Be(paymentId);
        result.OrderId.Should().Be(orderId);
        result.Amount.Should().Be(3000);

        _helper.Verify(h => h.GetPaymentOr404(paymentId), Times.Once);

        _cacheMock.Verify(c => c.SetDataAsync(
            $"payment:{paymentId}:order:{orderId}",
            It.Is<PaymentResponseDto>(dto => dto.Id == paymentId && dto.Amount == 3000),
            TimeSpan.FromMinutes(5)
        ), Times.Once);
    }

    [Fact]
    public async Task GetPaymentAsync_WhenOrderDoesNotBelongToUser_ThrowsBadRequestException()
    {
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var foreignOrder = OrderTestHelper.CreateTestOrder(Id: orderId, userId: otherUserId);

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(orderId))
            .ReturnsAsync(foreignOrder);

        Func<Task> action = async () => await _paymentService.GetPaymentAsync(userId, orderId, paymentId);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Order does not belong to user");

        _cacheMock.Verify(c => c.GetDataAsync<PaymentResponseDto>(It.IsAny<string>()), Times.Never);
        _helper.Verify(h => h.GetPaymentOr404(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetPaymentAsync_WhenCachedPaymentDoesNotBelongToOrder_ThrowsBadRequestException()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var otherOrderId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testOrder = OrderTestHelper.CreateTestOrder(Id: orderId, userId: userId);

        var cachedPaymentDto = new PaymentResponseDto
        {
            Id = paymentId,
            OrderId = otherOrderId,
            Amount = 1000
        };

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(orderId))
            .ReturnsAsync(testOrder);

        _cacheMock.Setup(c => c.GetDataAsync<PaymentResponseDto>($"payment:{paymentId}:order:{orderId}"))
            .ReturnsAsync(cachedPaymentDto);

        Func<Task> action = async () => await _paymentService.GetPaymentAsync(userId, orderId, paymentId);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Payment does not belong to order");

        _helper.Verify(h => h.GetPaymentOr404(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task GetPaymentAsync_WhenPaymentFromDbDoesNotBelongToOrder_ThrowsBadRequestException()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var otherOrderId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        var testUser = AuthTestHelper.CreateTestUser(Id: userId);
        var testOrder = OrderTestHelper.CreateTestOrder(Id: orderId, userId: userId);
        var foreignPayment = PaymentTestHelper.CreateTestPayment(Id: paymentId, OrderId: otherOrderId);

        _helper.Setup(h => h.GetUserOr404(userId))
            .ReturnsAsync(testUser);

        _helper.Setup(h => h.GetOrderOr404(orderId))
            .ReturnsAsync(testOrder);

        _cacheMock.Setup(c => c.GetDataAsync<PaymentResponseDto>($"payment:{paymentId}:order:{orderId}"))
            .ReturnsAsync((PaymentResponseDto?)null);

        _helper.Setup(h => h.GetPaymentOr404(paymentId))
            .ReturnsAsync(foreignPayment);

        Func<Task> action = async () => await _paymentService.GetPaymentAsync(userId, orderId, paymentId);

        await action.Should().ThrowAsync<BadRequestException>()
            .WithMessage("Payment does not belong to order");

        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<PaymentResponseDto>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task ProccessWebhook_SuccessfullResponse_ReturnsOk()
    {
        var providerPaymentId = $"mock_{Guid.NewGuid()}";
        var testOrder = OrderTestHelper.CreateTestOrder();
        var testPayment = PaymentTestHelper.CreateTestPayment(OrderId: testOrder.Id, ProviderPaymentId: providerPaymentId);

        var testWebhookDto = new PaymentWebhookDto
        {
            ProviderPaymentId = providerPaymentId,
            Status = PaymentStatus.Succeeded
        };

        _paymentRepositoryMock.Setup(r => r.GetPaymentWithProviderId(testWebhookDto.ProviderPaymentId))
            .ReturnsAsync(testPayment);

        _helper.Setup(h => h.GetOrderOr404(testPayment.OrderId))
            .ReturnsAsync(testOrder);

        var result = await _paymentService.ProcessWebhookAsync(testWebhookDto);

        result.Should().BeTrue();
        testPayment.Status.Should().Be(PaymentStatus.Succeeded);
        testOrder.status.Should().Be(OrderStatus.Paid);

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Notification>()), Times.Once);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Once);

        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Once);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(5));
    }

    [Fact]
    public async Task ProccessWebhook_IfPaymentNotFoundByProvider_ThrowsNotFoundException()
    {
        var providerPaymentId = $"mock_{Guid.NewGuid()}";

        var testWebhookDto = new PaymentWebhookDto
        {
            ProviderPaymentId = providerPaymentId,
            Status = PaymentStatus.Succeeded
        };

        _paymentRepositoryMock.Setup(r => r.GetPaymentWithProviderId(testWebhookDto.ProviderPaymentId))
            .ReturnsAsync((Payment?)null);

        Func<Task> action = async () => await _paymentService.ProcessWebhookAsync(testWebhookDto);

        await action.Should().ThrowAsync<NotFoundException>()
            .WithMessage("Payment not found");

        _notificationRepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Notification>()), Times.Never);

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(), Times.Never);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);

        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Never);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessWebhookAsync_WhenStatusTransitionIsInvalid_ThrowsBadRequestException()
    {
        var webhookDto = new PaymentWebhookDto
        {
            ProviderPaymentId = "mock_provider_123",
            Status = PaymentStatus.Pending
        };

        var payment = PaymentTestHelper.CreateTestPayment(
            paymentStatus: PaymentStatus.Succeeded
        );

        _paymentRepositoryMock.Setup(r => r.GetPaymentWithProviderId(webhookDto.ProviderPaymentId))
            .ReturnsAsync(payment);

        Func<Task> action = async () => await _paymentService.ProcessWebhookAsync(webhookDto);

        await action.Should().ThrowAsync<BadRequestException>();

        _helper.Verify(h => h.GetOrderOr404(It.IsAny<Guid>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Never);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ProcessWebhookAsync_WhenDbUpdateExceptionOccurs_RollsBackAndThrowsDatabaseException()
    {
        var webhookDto = new PaymentWebhookDto
        {
            ProviderPaymentId = "mock_provider_123",
            Status = PaymentStatus.Succeeded
        };

        var orderId = Guid.NewGuid();
        var payment = PaymentTestHelper.CreateTestPayment(OrderId: orderId, paymentStatus: PaymentStatus.Pending);
        var order = OrderTestHelper.CreateTestOrder(Id: orderId, status: OrderStatus.Pending);

        _paymentRepositoryMock.Setup(r => r.GetPaymentWithProviderId(webhookDto.ProviderPaymentId))
            .ReturnsAsync(payment);

        _helper.Setup(h => h.GetOrderOr404(orderId))
            .ReturnsAsync(order);

        _unitOfWorkMock.Setup(u => u.SaveChangesAsync())
            .ThrowsAsync(new DbUpdateException("DB Error", new Exception()));

        Func<Task> action = async () => await _paymentService.ProcessWebhookAsync(webhookDto);

        await action.Should().ThrowAsync<DatabaseException>()
            .WithMessage("Could not process payment webhook in the database.");

        _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.RollbackAsync(), Times.Once);
        _unitOfWorkMock.Verify(u => u.CommitAsync(), Times.Never);
        _cacheMock.Verify(c => c.InvalidatePaymentsWithStatusAsync(It.IsAny<CancellationToken>()), Times.Never);
        _cacheMock.Verify(c => c.RemoveDataAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPaymentsAdminAsync_WhenDataIsInCache_ReturnsCachedPaymentsWithoutHittingRepository()
    {
        var filterRequest = new FilterRequest
        {
            FromDate = new DateTime(2026, 10, 1, 12, 34, 56),
            ToDate = new DateTime(2026, 10, 20, 15, 43, 21),
            Limit = 100,
            Offset = 10
        };

        PaymentStatus? status = null;
        var expectedCacheKey =
            $"payments:status::from={filterRequest.FromDate?.Ticks}:to={filterRequest.ToDate?.Ticks}:limit=100:offset=10";

        var cachedPayments = new List<PaymentResponseDto>
        {
            new PaymentResponseDto
            {
                Id = Guid.NewGuid(),
                OrderId = Guid.NewGuid(),
                Amount = 1500,
                Status = PaymentStatus.Succeeded,
                ProviderPaymentId = "mock_provider_123",
                CreatedAt = DateTime.UtcNow
            }
        };

        _cacheMock.Setup(c => c.GetDataAsync<List<PaymentResponseDto>>(expectedCacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(cachedPayments);

        var result = await _paymentService.GetPaymentsAdminAsync(filterRequest, status);

        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(cachedPayments);

        _paymentRepositoryMock.Verify(r => r.GetPaymetsByStatusAsync(
            It.IsAny<DateTime?>(),
            It.IsAny<DateTime?>(),
            It.IsAny<PaymentStatus?>(),
            It.IsAny<int>(),
            It.IsAny<int>(),
            It.IsAny<CancellationToken>()), Times.Never);

        _cacheMock.Verify(c => c.SetDataAsync(
            It.IsAny<string>(),
            It.IsAny<List<PaymentResponseDto>>(),
            It.IsAny<TimeSpan?>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPaymentsAdminAsync_WhenCacheMiss_NormalizesParamsFetchesFromRepositoryMapsAndCaches()
    {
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

        var expectedCacheKey =
            $"payments:status::from={rawFromDate.Ticks}:to={rawToDate.Ticks}:limit=100:offset=10";

        var paymentId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var createdAt = new DateTime(2026, 10, 5, 14, 0, 0, DateTimeKind.Utc);
        var updatedAt = new DateTime(2026, 10, 5, 14, 5, 0, DateTimeKind.Utc);

        var dbPayments = new List<PaymentResponseDto>
        {
            new PaymentResponseDto
            {
                Id = paymentId,
                OrderId = orderId,
                Amount = 1500,
                Status = PaymentStatus.Pending,
                ProviderPaymentId = "mock_provider_123",
                CreatedAt = createdAt,
                UpdatedAt = updatedAt
            }
        };

        _cacheMock.Setup(c => c.GetDataAsync<List<PaymentResponseDto>>(expectedCacheKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync((List<PaymentResponseDto>?)null);

        _helper.Setup(h => h.DateTimeRoundToMinutes(rawFromDate, 5))
            .Returns(normalizedFrom);

        _helper.Setup(h => h.DateTimeRoundToMinutes(rawToDate, 5))
            .Returns(normalizedTo);

        _helper.Setup(h => h.ClampLimit(100))
            .Returns(50);

        _paymentRepositoryMock.Setup(r => r.GetPaymetsByStatusAsync(
                normalizedFrom,
                normalizedTo,
                null,
                50,
                10,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(dbPayments);

        var result = await _paymentService.GetPaymentsAdminAsync(filterRequest);

        result.Should().NotBeNull();
        result.Should().HaveCount(1);

        var dto = result.First();
        dto.Id.Should().Be(paymentId);
        dto.OrderId.Should().Be(orderId);
        dto.Amount.Should().Be(1500);
        dto.Status.Should().Be(PaymentStatus.Pending);
        dto.ProviderPaymentId.Should().Be("mock_provider_123");
        dto.CreatedAt.Should().Be(createdAt);
        dto.UpdatedAt.Should().Be(updatedAt);

        _helper.Verify(h => h.DateTimeRoundToMinutes(rawFromDate, 5), Times.Once);
        _helper.Verify(h => h.DateTimeRoundToMinutes(rawToDate, 5), Times.Once);
        _helper.Verify(h => h.ClampLimit(100), Times.Once);

        _paymentRepositoryMock.Verify(r => r.GetPaymetsByStatusAsync(
            normalizedFrom,
            normalizedTo,
            null,
            50,
            10,
            It.IsAny<CancellationToken>()), Times.Once);

        _cacheMock.Verify(c => c.SetDataAsync(
            expectedCacheKey,
            It.Is<List<PaymentResponseDto>>(list => list.Count == 1 && list[0].Id == paymentId),
            TimeSpan.FromMinutes(5),
            It.IsAny<CancellationToken>()
        ), Times.Once);
    }

    [Fact]
    public async Task GetPaymentsStatisticAsync_WhenDataIsInCache_ReturnsCachedStatisticsWithoutHittingRepository()
    {
        var cachedStats = new PaymentStatisticsDto
        {
            Total = 150,
            Successfull = 120,
            Failed = 20,
            Pending = 5,
            Refunded = 5,
            Revenue = 45000.50m
        };

        _cacheMock.Setup(c => c.GetDataAsync<PaymentStatisticsDto>("payments:total_statistic"))
            .ReturnsAsync(cachedStats);

        var result = await _paymentService.GetPaymentsStatisticAsync();

        result.Should().NotBeNull();
        result.Should().BeEquivalentTo(cachedStats);

        _paymentRepositoryMock.Verify(r => r.GetPaymentsStatisticsAsync(), Times.Never);
        _cacheMock.Verify(c => c.SetDataAsync(It.IsAny<string>(), It.IsAny<PaymentStatisticsDto>(), It.IsAny<TimeSpan>()), Times.Never);
    }

    [Fact]
    public async Task GetPaymentsStatisticAsync_WhenCacheMiss_FetchesFromRepositoryCachesAndReturnsStatistics()
    {
        var dbStats = new PaymentStatisticsDto
        {
            Total = 200,
            Successfull = 180,
            Failed = 10,
            Pending = 5,
            Refunded = 5,
            Revenue = 75000.00m
        };

        _cacheMock.Setup(c => c.GetDataAsync<PaymentStatisticsDto>("payments:total_statistic"))
            .ReturnsAsync((PaymentStatisticsDto?)null);

        _paymentRepositoryMock.Setup(r => r.GetPaymentsStatisticsAsync())
            .ReturnsAsync(dbStats);

        var result = await _paymentService.GetPaymentsStatisticAsync();

        result.Should().NotBeNull();
        result.Total.Should().Be(200);
        result.Successfull.Should().Be(180);
        result.Revenue.Should().Be(75000.00m);

        _paymentRepositoryMock.Verify(r => r.GetPaymentsStatisticsAsync(), Times.Once);

        _cacheMock.Verify(c => c.SetDataAsync(
            "payments:total_statistic",
            It.Is<PaymentStatisticsDto>(dto => dto.Total == 200 && dto.Revenue == 75000.00m),
            TimeSpan.FromMinutes(5)
        ), Times.Once);
    }
}