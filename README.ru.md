# ECommerceShop

Полноценное full-stack приложение интернет-магазина: React/Vite-интерфейс для покупателей и продавцов, ASP.NET Core Web API для бизнес-логики и административного управления, PostgreSQL для постоянного хранения данных и Redis для кэширования.

Проект разделен на два приложения:

- `frontend/` — React 19, TypeScript и Vite;
- `backend/` — ASP.NET Core Web API на .NET 10.

## Возможности

### Покупатели

- регистрация, вход и JWT-аутентификация;
- просмотр каталога, категорий, товаров и отзывов;
- поиск товаров и фильтрация по диапазону цены;
- корзина и управление товарными позициями;
- оформление и отслеживание заказов;
- отмена заказов;
- создание платежей;
- профиль пользователя и смена пароля;
- уведомления и отметка прочтения;
- список товаров пользователя по роли продавца.

### Продавцы

- создание и редактирование профиля продавца;
- загрузка изображений профиля;
- добавление, редактирование и удаление товаров;
- управление остатками и просмотр товаров без остатка;
- просмотр заказов и деталей заказов продавца.

### Администраторы и менеджмент

- управление пользователями и ролями;
- активация и деактивация пользователей;
- управление категориями;
- модерация продавцов и изменение статуса продавца;
- управление товарами;
- просмотр и изменение статусов заказов;
- просмотр и обработка платежей;
- создание общих уведомлений;
- дашборд общей аналитики;
- управление отзывами и уведомлениями.

## Технологический стек

### Backend

- C# / ASP.NET Core на .NET 10;
- Entity Framework Core 10;
- PostgreSQL;
- Redis и `StackExchange.Redis`;
- ASP.NET Core JWT Authentication;
- FluentValidation;
- BCrypt.Net-Next;
- Swagger/OpenAPI;
- Unit of Work и репозитории;
- xUnit, Moq и FluentAssertions.

### Frontend

- React 19;
- TypeScript;
- Vite;
- React Router;
- Axios;
- ESLint.

### Инфраструктура

- Docker Compose;
- PostgreSQL 18;
- Redis 7.4 Alpine;
- nginx для production-сборки frontend.

## Структура проекта

```text
ECommerceApp/
├── backend/
│   ├── src/App/
│   │   ├── Controllers/       # HTTP-контроллеры и маршруты
│   │   ├── Services/          # Бизнес-логика
│   │   ├── Repositories/      # Доступ к данным
│   │   ├── Models/            # Сущности базы данных
│   │   ├── DTOs/              # Контракты API
│   │   ├── Validators/        # FluentValidation правила
│   │   ├── Transactions/      # Unit of Work
│   │   ├── Database/          # DbContext
│   │   ├── Migrations/        # Миграции Entity Framework
│   │   ├── Enum/              # Роли, статусы и перечисления
│   │   └── Exceptions/        # Обработка ошибок
│   └── test/App.Tests/        # Unit-тесты
├── frontend/
│   └── src/
│       ├── api/               # Axios-клиент и запросы API
│       ├── pages/             # Страницы приложения
│       ├── components/        # Общие компоненты
│       ├── types/             # TypeScript-типы
│       └── style/             # CSS-модули и стили страниц
├── docker-compose.yml
└── README.md
```

## Основные сущности

- `User` и роли;
- `Category`;
- `Product`;
- `SellerProfile`;
- `Cart` и `CartItem`;
- `Order` и `OrderItem`;
- `Payment`;
- `Review`;
- `Notification`.

Роли приложения:

- `DefaultUser`;
- `Seller`;
- `Manager`;
- `Moderator`;
- `Admin`.

## API

По умолчанию API доступен по адресу:

```text
http://localhost:8080
```

Swagger UI:

```text
http://localhost:8080/swagger
```

Swagger включается в среде `Development`.

Основные группы маршрутов:

| Контроллер | Префикс | Назначение |
|---|---|---|
| `AuthContoller` | `/api/AuthContoller` | регистрация и вход |
| `UserContoller` | `/api/UserContoller` | профили, пароль и управление пользователями |
| `CategoryController` | `/api/CategoryController` | категории |
| `SellerProfileController` | `/api/SellerProfileController` | профили продавцов |
| `ProductController` | `/api/ProductController` | товары и поиск |
| `CartController` | `/api/CartController` | корзина |
| `CartItemController` | `/api/CartItemController` | товарные позиции корзины |
| `OrderController` | `/api/OrderController` | заказы и статусы |
| `PaymentController` | `/api/PaymentController` | платежи |
| `ReviewController` | `/api/ReviewController` | отзывы |
| `NotificationController` | `/api/NotificationController` | уведомления |
| `GeneralAnalyticController` | `/api/GeneralAnalyticController` | аналитика |

Большинство методов защищены `[Authorize]`. Отдельные административные операции требуют ролей `Admin`, `Manager`, `Moderator` или `Seller`.

## Redis-кэширование

Redis используется как распределенный кэш для пользователей, товаров, категорий, корзины, заказов, платежей, отзывов, уведомлений, профилей продавцов и общей аналитики.

Реализация находится в `RedisCacheService`:

- `GetDataAsync<T>` читает значение из `IDistributedCache`;
- `SetDataAsync<T>` сериализует объект в JSON;
- стандартный TTL составляет 5 минут;
- `RemoveDataAsync` удаляет конкретный ключ;
- `InvalidateByPatternAsync` удаляет набор ключей через Redis SCAN;
- методы доменной инвалидации обновляют наборы пользовательских заказов, заказов продавца, административных заказов и платежей.

Сервис автоматически инвалидирует кэш после изменения данных:

- создание или отмена заказа очищает связанные данные корзины, товаров, заказов пользователя и продавца;
- изменение статуса заказа очищает кэш заказов по статусу и детали конкретных заказов;
- создание или обновление платежа очищает платежные выборки, статистику, связанные данные заказа и общую аналитику;
- создание, редактирование и удаление пользователей, продавцов, товаров и отзывов очищают только связанные кэш-ключи;
- аналитические выборки обновляются после изменения сущностей, влияющих на итоговые показатели.

Примеры ключей:

```text
Shop_orders:<userId>:<status>:<page>:<pageSize>
Shop_orders:seller:<sellerUserId>:<page>:<pageSize>
Shop_orders:status:<status>:<page>:<pageSize>
Shop_payments:status:<status>:<page>:<pageSize>
Shop_products:<categoryId>:<search>:<sorting>
Shop_general_analytics
```

Префикс `Shop_` задается в `Program.cs`. Подключение использует `IConnectionMultiplexer` для поиска и удаления ключей по шаблону, а `IDistributedCache` — для чтения и записи кэшированных JSON-данных.

## Запуск через Docker Compose

Docker Compose запускает backend, frontend, PostgreSQL и Redis.

```bash
docker compose up --build
```

После запуска:

| Сервис | Адрес |
|---|---|
| Frontend | `http://localhost:3000` |
| Backend | `http://localhost:8080` |
| Swagger | `http://localhost:8080/swagger` |
| PostgreSQL | `localhost:5432` |
| Redis | `localhost:6379` |

Остановить сервисы:

```bash
docker compose down
```

Удалить контейнеры вместе с данными PostgreSQL и Redis:

```bash
docker compose down -v
```

## Локальный запуск

Требования:

- .NET SDK 10;
- Node.js 20+;
- npm;
- PostgreSQL;
- Redis.

### 1. Запустить PostgreSQL и Redis

```bash
docker run --name shop-db \
  -e POSTGRES_DB=shop_db \
  -e POSTGRES_USER=admin \
  -e POSTGRES_PASSWORD=shop1234 \
  -p 5432:5432 \
  -d postgres:18

docker run --name redis-cache \
  -p 6379:6379 \
  -d redis:7.4-alpine \
  redis-server --appendonly yes --requirepass StrongSecurePassword123
```

### 2. Применить миграции и запустить backend

```bash
cd backend/src/App
dotnet tool restore
dotnet ef database update
dotnet run
```

Backend использует конфигурацию из `appsettings.json` или переменные окружения. Для локального подключения PostgreSQL задано:

```text
Host=localhost;Port=5432;Database=shop_db;Username=admin;Password=shop1234
```

Для локального подключения Redis:

```text
localhost:6379,password=StrongSecurePassword123
```

### 3. Запустить frontend

```bash
cd frontend
npm install
npm run dev
```

Frontend будет доступен по адресу:

```text
http://localhost:5173
```

## Конфигурация

### Backend

Основные параметры находятся в `backend/src/App/appsettings.json`:

```json
{
  "Jwt": {
    "Key": "super-secret-key-for-ecommerce-api-2026",
    "Issuer": "EcommerceApi",
    "Audience": "EcommerceClient"
  },
  "ConnectionStrings": {
    "Redis": "localhost:6379,password=StrongSecurePassword123",
    "DefaultConnection": "Host=localhost;Port=5432;Database=shop_db;Username=admin;Password=shop1234"
  }
}
```

Docker Compose передает отдельные настройки backend через переменные окружения. Перед размещением приложения в production все секреты и пароли необходимо заменить и передавать через безопасный secret manager или переменные окружения.

### Frontend

API-клиент использует переменную окружения:

```bash
VITE_API_URL=http://localhost:8080/api
```

Если переменная не задана, используется тот же адрес по умолчанию.

## Маршруты frontend

- `/` — главная;
- `/main` — каталог;
- `/login` — вход;
- `/register` — регистрация;
- `/product/:id` — товар;
- `/cart` — корзина;
- `/orders` — заказы пользователя;
- `/notifications` — уведомления;
- `/seller/profile` — профиль продавца;
- `/seller/products` — товары продавца;
- `/user/profile` — профиль пользователя;
- `/admin/*` — административные страницы.

Frontend сохраняет JWT в `localStorage` и автоматически добавляет токен в заголовок `Authorization: Bearer <token>`.

## Основные бизнес-процессы

### Регистрация и вход

1. Пользователь отправляет данные регистрации.
2. Backend проверяет DTO через FluentValidation.
3. Пароль хешируется с помощью BCrypt.
4. При входе возвращается JWT-токен.
5. Frontend сохраняет токен и использует его в последующих запросах.

### Корзина и оформление заказа

1. Пользователь добавляет товар в корзину.
2. Backend проверяет наличие и обновляет позиции корзины.
3. Пользователь создает заказ.
4. Сервис формирует элементы заказа и изменяет остатки товаров.
5. Сервис очищает кэш корзины, товаров и связанных заказов.
6. Для заказа создается платеж.

### Изменение статуса заказа

Изменение статуса выполняется через сервис заказа и вызывает обновление зависимых выборок:

- кэш конкретного заказа;
- пользовательские выборки заказов;
- выборки заказов продавца;
- выборки административных заказов по статусам;
- при необходимости кэш товаров и общей аналитики.

### Обработка платежа

Административное обновление платежа инвалидирует:

- выборки платежей по статусам;
- статистику платежей;
- конкретный кэш платежа;
- связь платежа с заказом;
- кэш заказа;
- общую аналитика.

## Тестирование

Backend покрыт unit-тестами для сервисов авторизации, пользователей, ролей, товаров, категорий, продавцов, корзины, заказов, платежей, отзывов и уведомлений.

Запуск всех тестов:

```bash
dotnet test backend/test/App.Tests/App.Tests.csproj
```

Запуск тестов одного проекта из каталога тестов:

```bash
cd backend/test/App.Tests
dotnet test
```

Сбор coverage:

```bash
dotnet test backend/test/App.Tests/App.Tests.csproj --collect:"XPlat Code Coverage"
```

## Полезные команды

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

## Типовые проблемы

### Не открывается Swagger

Проверьте, что backend запущен и среда установлена как `Development`. В Swagger UI используется порт `8080`.

### Frontend не подключается к API

Проверьте `VITE_API_URL` и отсутствие проблем с CORS. По умолчанию клиент использует `http://localhost:8080/api`.

### Ошибка подключения к PostgreSQL

Проверьте учетные данные в `appsettings.json` или переменные окружения Docker Compose и убедитесь, что применены миграции.

### Ошибка подключения к Redis

Проверьте пароль Redis и строку подключения:

```text
localhost:6379,password=StrongSecurePassword123
```

Для Docker Compose имя хоста Redis внутри сети контейнеров — `redis`, а не `localhost`.

### Ошибка JWT

Проверьте совпадение `Jwt:Key`, `Jwt:Issuer` и `Jwt:Audience` на backend и корректность заголовка:

```text
Authorization: Bearer <access_token>
```

## Безопасность

- JWT-аутентификация;
- ограничение методов по ролям;
- BCrypt-хеширование паролей;
- FluentValidation;
- CORS для frontend;
- проверка авторизации на сервере;
- исключение чувствительных данных из публичных ответов — обязательное правило для дальнейшего production-усиления.

## Ограничения проекта

- backend является монолитом;
- Docker Compose настроен для разработки;
- перед production-развертыванием необходимо заменить секреты, добавить HTTPS и внешнее управление секретами;
- Redis должен использоваться с отдельными volume и резервным копированием в зависимости от требований к доступности;
- миграции следует применять явно или через управляемый startup-process.

## Лицензия

Файл лицензии в репозитории отсутствует. Перед публичным распространением проекта следует выбрать и добавить подходящую лицензию.
