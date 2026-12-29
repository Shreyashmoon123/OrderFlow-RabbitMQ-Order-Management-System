# OrderFlow – Full-Stack Order Management System

OrderFlow is a full-stack Order Management System built with **ASP.NET Core Web API, Clean Architecture, Angular, SQL Server, and RabbitMQ**.

The application allows users to create and manage customer orders. RabbitMQ handles asynchronous order-created events, while a separate .NET Worker Service processes orders in the background and updates their status.

## Tech Stack

| Layer | Technologies |
|---|---|
| Backend | C#, .NET 10, ASP.NET Core Web API |
| Architecture | Clean Architecture |
| Frontend | Angular 22, TypeScript, HTML, CSS |
| Database | SQL Server, Entity Framework Core |
| Messaging | RabbitMQ |
| Background Processing | .NET Worker Service |
| API Documentation | Swagger |
| Testing | xUnit |

## Features

- Create customer orders with multiple order items.
- Calculate order totals automatically.
- View all orders and individual order details.
- Validate order input.
- Store order information in SQL Server using Entity Framework Core.
- Publish order-created events to RabbitMQ.
- Process events asynchronously using a .NET Worker Service.
- Update order status during background processing.
- Angular dashboard and order management interface.
- Centralized API exception handling.
- Unit tests for application services and message processing.

## Architecture

The solution follows Clean Architecture and separates responsibilities into different projects.

```text
OrderFlow
│
├── OrderFlow.Backend
│   ├── OrderFlow.Domain
│   ├── OrderFlow.Application
│   ├── OrderFlow.Infrastructure
│   ├── OrderFlow.API
│   ├── OrderFlow.Worker
│   └── OrderFlow.Tests
│
└── OrderFlow.Frontend
    └── Angular Application
```

### Project Responsibilities

- **Domain:** Core entities and business enums.
- **Application:** DTOs, interfaces, and application services.
- **Infrastructure:** SQL Server, repositories, and RabbitMQ publisher implementation.
- **API:** HTTP endpoints and request handling.
- **Worker:** Consumes RabbitMQ messages and processes orders in the background.
- **Tests:** Unit tests for application and message-processing logic.
- **Frontend:** Angular user interface.

## Order Processing Flow

```text
Angular Frontend
       |
       v
ASP.NET Core Web API
       |
       v
Order Service
       |
       +------> SQL Server
       |
       v
RabbitMQ Exchange
       |
       v
Order Queue
       |
       v
.NET Background Worker
       |
       v
Update Order Status
       |
       v
SQL Server
```

When a customer creates an order:

1. Angular sends the order request to the Web API.
2. The API validates the request.
3. The order is saved in SQL Server.
4. An order-created event is published to RabbitMQ.
5. The Worker consumes the event.
6. The Worker processes the order and updates its status.
7. The frontend can retrieve the updated order status through the API.

## Order Status

| Status | Value |
|---|---:|
| Pending | 1 |
| Processing | 2 |
| Completed | 3 |
| Failed | 4 |
| Cancelled | 5 |

## Prerequisites

Install the following:

- .NET 10 SDK
- Node.js and npm
- Angular CLI
- Docker Desktop
- Git
- SQL Server
- RabbitMQ

## Getting Started

### 1. Clone the Repository

```bash
git clone https://github.com/YOUR_USERNAME/OrderFlow-RabbitMQ-Order-Management-System.git

cd OrderFlow
```

### 2. Configure SQL Server and RabbitMQ

Start SQL Server and RabbitMQ using Docker or your existing local containers.

RabbitMQ Management Dashboard:

```text
http://localhost:15672
```

Default local development credentials:

```text
Username: guest
Password: guest
```

Configure the SQL Server connection string and RabbitMQ settings in the backend configuration files. Use your own local credentials; do not commit passwords or secrets.

Ensure the database `OrderFlowDB` exists and apply the existing EF Core migrations.

### 3. Run the Backend API

Open a terminal:

```bash
cd OrderFlow.Backend

dotnet restore
dotnet build OrderFlow.slnx

dotnet run --project OrderFlow.API/OrderFlow.API.csproj
```

API:

```text
http://localhost:5242
```

Swagger:

```text
http://localhost:5242/swagger
```

### 4. Run the RabbitMQ Worker

Open another terminal:

```bash
cd OrderFlow.Backend

dotnet run --project OrderFlow.Worker/OrderFlow.Worker.csproj
```

Keep the Worker running to consume messages from RabbitMQ.

### 5. Run the Angular Frontend

Open another terminal:

```bash
cd OrderFlow.Frontend

npm install
npx ng serve
```

Frontend:

```text
http://localhost:4200
```

## API Endpoints

| Method | Endpoint | Description |
|---|---|---|
| POST | `/api/Orders` | Create an order |
| GET | `/api/Orders` | Retrieve all orders |
| GET | `/api/Orders/{id}` | Retrieve order details |

## RabbitMQ Configuration

| Setting | Value |
|---|---|
| Exchange | `orderflow.exchange` |
| Queue | `order.created.queue` |
| Routing Key | `order.created` |
| Exchange Type | Direct |

## Running Tests

From the backend directory:

```bash
dotnet test OrderFlow.slnx
```

## Learning Outcomes

This project demonstrates practical implementation of:

- Clean Architecture in ASP.NET Core.
- Dependency Injection and Repository Pattern.
- Entity Framework Core and SQL Server.
- Asynchronous messaging with RabbitMQ.
- Background processing using .NET Worker Services.
- Angular integration with REST APIs.
- Unit testing with xUnit.

## Author

**Shreyash Katiyar**

GitHub: https://github.com/Shreyashmoon123
