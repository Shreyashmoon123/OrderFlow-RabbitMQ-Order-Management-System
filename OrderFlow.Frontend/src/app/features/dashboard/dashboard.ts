import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { OrderResponse, OrderStatus, ParsedApiError } from '../../core/models/order.model';
import { OrderApiService } from '../../core/services/order-api.service';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge';

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.css'
})
export class DashboardComponent implements OnInit {
  private readonly orderApi = inject(OrderApiService);

  protected readonly orders = signal<OrderResponse[]>([]);
  protected readonly loading = signal(true);
  protected readonly errorMessage = signal<string | null>(null);

  protected readonly stats = computed(() => {
    const all = this.orders();
    let pending = 0;
    let processing = 0;
    let completed = 0;
    let failed = 0;
    let revenue = 0;

    for (const order of all) {
      switch (order.status) {
        case OrderStatus.Pending:
          pending++;
          revenue += order.totalAmount;
          break;
        case OrderStatus.Processing:
          processing++;
          revenue += order.totalAmount;
          break;
        case OrderStatus.Completed:
          completed++;
          revenue += order.totalAmount;
          break;
        case OrderStatus.Failed:
          failed++;
          break;
      }
    }

    return {
      total: all.length,
      pending,
      processing,
      completed,
      failed,
      revenue
    };
  });

  protected readonly recentOrders = computed(() => this.orders().slice(0, 8));

  ngOnInit(): void {
    this.loadOrders();
  }

  protected loadOrders(): void {
    this.loading.set(true);
    this.errorMessage.set(null);

    this.orderApi.getOrders().subscribe({
      next: data => {
        this.orders.set(data);
        this.loading.set(false);
      },
      error: (err: ParsedApiError) => {
        this.errorMessage.set(err.message);
        this.loading.set(false);
      }
    });
  }
}
