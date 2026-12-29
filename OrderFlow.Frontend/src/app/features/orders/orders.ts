import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import {
  ORDER_STATUS_OPTIONS,
  OrderResponse,
  OrderStatus,
  ParsedApiError
} from '../../core/models/order.model';
import { OrderApiService } from '../../core/services/order-api.service';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge';

@Component({
  selector: 'app-orders',
  imports: [RouterLink, FormsModule, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './orders.html',
  styleUrl: './orders.css'
})
export class OrdersComponent implements OnInit {
  private readonly orderApi = inject(OrderApiService);

  protected readonly statusOptions = ORDER_STATUS_OPTIONS;

  protected readonly orders = signal<OrderResponse[]>([]);
  protected readonly loading = signal(true);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly searchQuery = signal('');
  protected readonly selectedStatus = signal<OrderStatus | 'all'>('all');

  protected readonly filteredOrders = computed(() => {
    const query = this.searchQuery().trim().toLowerCase();
    const statusFilter = this.selectedStatus();

    return this.orders().filter(order => {
      if (statusFilter !== 'all' && order.status !== statusFilter) {
        return false;
      }

      if (!query) {
        return true;
      }

      return (
        order.orderNumber.toLowerCase().includes(query) ||
        order.customerName.toLowerCase().includes(query) ||
        order.customerEmail.toLowerCase().includes(query)
      );
    });
  });

  protected readonly hasActiveFilters = computed(
    () => this.searchQuery().trim().length > 0 || this.selectedStatus() !== 'all'
  );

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

  protected onStatusChange(value: string): void {
    if (value === 'all') {
      this.selectedStatus.set('all');
      return;
    }

    const parsed = Number(value);
    if (parsed >= 1 && parsed <= 5) {
      this.selectedStatus.set(parsed as OrderStatus);
    }
  }

  protected clearFilters(): void {
    this.searchQuery.set('');
    this.selectedStatus.set('all');
  }
}
