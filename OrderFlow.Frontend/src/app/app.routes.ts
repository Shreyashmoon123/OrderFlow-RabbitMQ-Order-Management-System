import { Routes } from '@angular/router';
import { CreateOrderComponent } from './features/create-order/create-order';
import { DashboardComponent } from './features/dashboard/dashboard';
import { OrderDetailsComponent } from './features/order-details/order-details';
import { OrdersComponent } from './features/orders/orders';

export const routes: Routes = [
  { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
  { path: 'dashboard', component: DashboardComponent, title: 'Dashboard — OrderFlow' },
  { path: 'orders', component: OrdersComponent, title: 'Orders — OrderFlow' },
  { path: 'orders/new', component: CreateOrderComponent, title: 'Create Order — OrderFlow' },
  { path: 'orders/:id', component: OrderDetailsComponent, title: 'Order Details — OrderFlow' },
  { path: '**', redirectTo: 'dashboard' }
];
