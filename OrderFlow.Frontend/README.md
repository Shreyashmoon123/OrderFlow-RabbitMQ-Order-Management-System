# OrderFlow Frontend

Angular 22 standalone dashboard for the **OrderFlow** Order Management System.

## Features

- **Dashboard:** Real-time KPI cards (Total, Pending, Processing, Completed, Failed, Total Order Revenue) and recent orders table.
- **Orders:** Search by order number/customer name/email, filter by status, refresh, and view order details.
- **Create Order:** Dynamic line-item form with live line/grand total calculation, validation, and RFC 7807 backend error handling.
- **Order Details:** Full order breakdown, visual `Pending → Processing → Completed` status stepper (plus `Failed`/`Cancelled` states), manual refresh, and automatic status polling while active.

## Configuration

The backend API base URL is configured in:

- `src/environments/environment.ts` (production)
- `src/environments/environment.development.ts` (development)

Default API URL: `http://localhost:5242/api`

## Commands

```bash
npm install
npm start       # Serves http://localhost:4200
npm run build   # Builds production bundle to dist/order-flow
```
