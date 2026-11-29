# ECommerceShop

A full-stack e-commerce application with a React and TypeScript storefront, an ASP.NET Core Web API, PostgreSQL persistence, and Redis caching.

The project is organized into two applications:

- `frontend/` — React 19, TypeScript, Vite, and React Router;
- `backend/` — ASP.NET Core Web API on .NET 10.

## Features

### Customers

- User registration and JWT authentication
- Product catalog and category browsing
- Product search and price filtering
- Shopping cart management
- Order placement and order history
- Order cancellation
- Payment creation
- User profile and password management
- Reviews and notifications

### Sellers

- Seller profile creation and updates
- Seller profile image uploads
- Product creation, editing, and deletion
- Stock and out-of-stock management
- Seller order and order-detail views

### Administrators and Managers

- User and role management
- User activation and deactivation
- Category management
- Seller moderation
- Product moderation
- Order status management
- Payment management
- Notifications and review management
- General store analytics

## Technology Stack

### Backend

- C# and ASP.NET Core .NET 10
- Entity Framework Core
- PostgreSQL
- Redis and StackExchange.Redis
- JWT authentication
- FluentValidation
- BCrypt.Net-Next
- Swagger/OpenAPI
- Repository and Unit of Work patterns
- xUnit, Moq, and FluentAssertions

### Frontend

- React 19
- TypeScript
- Vite
- React Router
- Axios
- ESLint

### Infrastructure

- Docker Compose
- PostgreSQL 18
- Redis 7.4 Alpine
- nginx for the frontend production build

## Project Structure

```text
ECommerceApp/
├── backend/
│   ├── src/App/
│   │   ├── Controllers/
│   │   ├── Services/
│   │   │   └── Caching/
│   │   ├── Repositories/
│   │   ├── Models/
│   │   ├── DTOs/
│   │   ├── Validators/
│   │   ├── Transactions/
│   │   ├── Database/
│   │   ├── Migrations/
│   │   ├── Enum/
│   │   └── Exceptions/
│   └── test/App.Tests/
├── frontend/
│   └── src/
│       ├── api/
│       ├── pages/
│       ├── components/
│       ├── types/
│       └── style/
├── docker-compose.yml
└── README.md
```

## Main Domain Entities

- `User`
- `Category`
- `Product`
- `SellerProfile`
- `Cart` and `CartItem`
- `Order` and `OrderItem`
- `Payment`
- `Review`
- `Notification`

Supported roles:

- `DefaultUser`
- `Seller`
- `Manager`
- `Moderator`
- `Admin`

## API

The API runs on port `8080` by default:

```text
http://localhost:8080
```

Swagger UI:

```text
http://localhost:8080/swagger
```

Swagger is enabled in the `Development` environment.

| Controller | Route prefix | Responsibility |
|---|---|---|
| `AuthContoller` | `/api/AuthContoller` | Registration and login |
| `UserContoller` | `/api/UserContoller` | Profiles, passwords, and user management |
| `CategoryController` | `/api/CategoryController` | Categories |
| `SellerProfileController` | `/api/SellerProfileController` | Seller profiles |
| `ProductController` | `/api/ProductController` | Products and search |
| `CartController` | `/api/CartController` | Shopping cart |
| `CartItemController` | `/api/CartItemController` | Cart items |
| `OrderController` | `/api/OrderController` | Orders and order statuses |
| `PaymentController` | `/api/PaymentController` | Payments |
| `ReviewController` | `/api/ReviewController` | Product reviews |
| `NotificationController` | `/api/NotificationController` | Notifications |
| `GeneralAnalyticController` | `/api/GeneralAnalyticController` | Store analytics |

Most endpoints require authentication. Administrative operations require roles such as `Admin`, `Manager`, or `Moderator`, while seller operations require the `Seller` role.

## Redis Caching

Redis is used as a distributed cache for users, products, categories, carts, orders, payments, reviews, notifications, seller profiles, and analytics.

The implementation is located in `Services/Caching/RedisCacheService.cs` and provides:

- `GetDataAsync<T>` — reads and deserializes cached JSON;
- `SetDataAsync<T>` — serializes and stores a value;
- a default absolute TTL of 5 minutes;
- `RemoveDataAsync` — removes a specific cache key;
- `InvalidateByPatternAsync` — removes keys matching a Redis pattern;
- order and payment invalidation helpers for domain-specific cache groups.

Cache entries are invalidated automatically after successful mutations:

- Creating or cancelling an order invalidates cart, product, customer-order, and seller-order cache entries.
- Updating an order status invalidates order-detail and status-filtered order entries.
- Creating or updating a payment invalidates payment lists, payment statistics, related order entries, and analytics.
- Updating users, sellers, products, categories, reviews, and notifications invalidates their related cache keys.
- Analytics are invalidated after data changes that affect dashboard totals.

Example cache-key patterns:

```text
Shop_orders:<userId>:<status>:<page>:<pageSize>
Shop_orders:seller:<sellerUserId>:<page>:<pageSize>
Shop_orders:status:<status>:<page>:<pageSize>
Shop_payments:status:<status>:<page>:<pageSize>
Shop_products:<categoryId>:<search>:<sorting>
Shop_general_analytics
```

The `Shop_` prefix is configured in `Program.cs`. Pattern invalidation uses `IConnectionMultiplexer` and Redis server key scanning, while service reads and writes use `IDistributedCache`.

## Running with Docker Compose

Docker Compose starts the backend, frontend, PostgreSQL, and Redis:

```bash
docker compose up --build
```

Available endpoints:

| Service | Address |
|---|---|
| Frontend | `http://localhost:3000` |
| Backend | `http://localhost:8080` |
| Swagger | `http://localhost:8080/swagger` |
| PostgreSQL | `localhost:5432` |
| Redis | `localhost:6379` |

Stop the containers:

```bash
docker compose down
```

Stop the containers and remove PostgreSQL and Redis volumes:

```bash
docker compose down -v
```

## Local Development

### Requirements

- .NET SDK 10
- Node.js 20 or newer
- npm
- PostgreSQL
- Redis

### 1. Start PostgreSQL

```bash
docker run --name shop-db \
  -e POSTGRES_DB=shop_db \
  -e POSTGRES_USER=admin \
  -e POSTGRES_PASSWORD=shop1234 \
  -p 5432:5432 \
  -d postgres:18
```

### 2. Start Redis

```bash
docker run --name redis-cache \
  -p 6379:6379 \
  -d redis:7.4-alpine \
  redis-server --appendonly yes --requirepass StrongSecurePassword123
```

### 3. Apply migrations and start the backend

```bash
cd backend/src/App
dotnet tool restore
dotnet ef database update
dotnet run
```

Local PostgreSQL connection:

```text
Host=localhost;Port=5432;Database=shop_db;Username=admin;Password=shop1234
```

Local Redis connection:

```text
localhost:6379,password=StrongSecurePassword123
```

### 4. Start the frontend

```bash
cd frontend
npm install
npm run dev
```

The frontend is available at:

```text
http://localhost:5173
```

## Configuration

### Backend

Backend settings are located in `backend/src/App/appsettings.json`:

```json
{
  "Jwt": {
    "Key": "super-secret-key-for-ecommerce-api-2026",
    "Issuer": "EcommerceApi",
    "Audience": "EcommerceClient"
  },
  "ConnectionStrings": {
    "Redis": "redis:6379,password=StrongSecurePassword123",
    "DefaultConnection": "Host=localhost;Port=5432;Database=shop_db;Username=admin;Password=shop1234"
  }
}
```

Docker Compose passes the database and Redis connection values through environment variables.

Replace all development secrets and credentials before deploying to production. Use environment variables or a secret manager rather than committing credentials to source control.

### Frontend

Set the API URL with:

```bash
VITE_API_URL=http://localhost:8080/api
```

The frontend fallback value is:

```text
http://localhost:8080/api
```

## Frontend Routes

- `/` — home page
- `/main` — storefront catalog
- `/login` — login
- `/register` — registration
- `/product/:id` — product details
- `/cart` — shopping cart
- `/orders` — customer orders
- `/notifications` — notifications
- `/seller/profile` — seller profile
- `/seller/products` — seller products
- `/user/profile` — customer profile
- `/admin/*` — administrative pages

The frontend stores the JWT in `localStorage` and adds it to API requests as:

```text
Authorization: Bearer <access_token>
```

## Main Business Flows

### Registration and Login

1. The client sends registration or login data.
2. FluentValidation validates request DTOs.
3. Passwords are hashed with BCrypt.
4. Login returns a signed JWT.
5. The frontend stores the token and attaches it to later API calls.

### Cart and Checkout

1. The user adds a product to the cart.
2. The backend validates and updates cart quantities.
3. The user creates an order.
4. The order service creates order items and adjusts stock.
5. The order service invalidates cart, product, customer-order, and seller-order cache entries.
6. A payment is created for the order.

### Order Status Updates

An order-status mutation updates:

- the specific order cache entry;
- user order collections;
- seller order collections;
- admin order lists filtered by status;
- product or analytics caches when stock or totals change.

### Payment Processing

A payment update invalidates:

- payment lists filtered by status;
- payment statistics;
- the specific payment entry;
- the payment-to-order relationship;
- the related order entry;
- general analytics.

## Testing

The backend unit-test project contains service tests for authentication, users, roles, categories, sellers, products, carts, orders, payments, reviews, and notifications.

Run all backend tests:

```bash
dotnet test backend/test/App.Tests/App.Tests.csproj
```

Run tests from the test project directory:

```bash
cd backend/test/App.Tests
dotnet test
```

Run tests with coverage:

```bash
dotnet test backend/test/App.Tests/App.Tests.csproj --collect:"XPlat Code Coverage"
```

## Useful Commands

### Backend

```bash
cd backend/src/App
dotnet restore
dotnet build
dotnet run
```

### Frontend

```bash
cd frontend
npm install
npm run build
npm run dev
npm run lint
```

### Docker

```bash
docker compose up --build
docker compose ps
docker compose logs -f backend
docker compose logs -f redis
docker compose down
```

## Troubleshooting

### Swagger does not open

Make sure the backend is running and the application environment is `Development`. Swagger is available on port `8080`.

### Frontend cannot connect to the API

Check `VITE_API_URL` and CORS settings. The default API URL is `http://localhost:8080/api`.

### PostgreSQL connection fails

Verify the connection string or Docker Compose environment variables and apply migrations before starting the API.

### Redis connection fails

Check the Redis password and connection string:

```text
localhost:6379,password=StrongSecurePassword123
```

Inside the Docker network, the Redis host name is `redis`, not `localhost`.

### JWT authentication fails

Verify that `Jwt:Key`, `Jwt:Issuer`, and `Jwt:Audience` match the backend configuration and that requests include:

```text
Authorization: Bearer <access_token>
```

## Security

- JWT authentication
- Role-based authorization
- BCrypt password hashing
- FluentValidation request validation
- CORS configuration
- Server-side authorization checks
- HTTPS and external secret management must be added before production deployment

## Project Limitations

- The backend is a monolith rather than a microservices architecture.
- Docker Compose is development-oriented.
- Development credentials must be replaced before production use.
- Redis cache data and PostgreSQL data require appropriate persistence and backup strategies.
- Database migrations should be managed explicitly in deployment pipelines.

## License

No license file is currently included. Add an appropriate `LICENSE` file before distributing or publishing the project.
