import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { OrderResponse, OrderStatus, ParsedApiError, getStatusMeta } from '../../core/models/order.model';
import { OrderApiService } from '../../core/services/order-api.service';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge';

interface ProgressStep {
  status: OrderStatus;
  label: string;
  description: string;
  state: 'completed' | 'active' | 'upcoming';
}

@Component({
  selector: 'app-order-details',
  imports: [RouterLink, CurrencyPipe, DatePipe, StatusBadgeComponent],
  templateUrl: './order-details.html',
  styleUrl: './order-details.css'
})
export class OrderDetailsComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly orderApi = inject(OrderApiService);
  private readonly destroyRef = inject(DestroyRef);

  private pollTimer: ReturnType<typeof setInterval> | null = null;
  private currentOrderId = '';

  protected readonly order = signal<OrderResponse | null>(null);
  protected readonly loading = signal(true);
  protected readonly refreshing = signal(false);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly errorStatus = signal<number>(0);
  protected readonly autoRefreshing = signal(false);

  protected readonly statusMeta = computed(() => {
    const current = this.order();
    return current ? getStatusMeta(current.status) : null;
  });

  protected readonly isTerminalFailure = computed(() => {
    const status = this.order()?.status;
    return status === OrderStatus.Failed || status === OrderStatus.Cancelled;
  });

  protected readonly progressSteps = computed<ProgressStep[]>(() => {
    const status = this.order()?.status ?? OrderStatus.Pending;

    const stepState = (target: OrderStatus): ProgressStep['state'] => {
      if (status === OrderStatus.Failed || status === OrderStatus.Cancelled) {
        return target === OrderStatus.Pending ? 'completed' : 'upcoming';
      }
      if (status === OrderStatus.Completed) {
        return 'completed';
      }
      if (status > target) {
        return 'completed';
      }
      if (status === target) {
        return 'active';
      }
      return 'upcoming';
    };

    return [
      {
        status: OrderStatus.Pending,
        label: 'Pending',
        description: 'Order persisted and queued',
        state: stepState(OrderStatus.Pending)
      },
      {
        status: OrderStatus.Processing,
        label: 'Processing',
        description: 'Worker processing message',
        state: stepState(OrderStatus.Processing)
      },
      {
        status: OrderStatus.Completed,
        label: 'Completed',
        description: 'Processing finished',
        state: stepState(OrderStatus.Completed)
      }
    ];
  });

  ngOnInit(): void {
    this.destroyRef.onDestroy(() => this.stopPolling());

    this.route.paramMap
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(params => {
        const id = params.get('id');
        this.stopPolling();

        if (!id) {
          this.loading.set(false);
          this.errorMessage.set('Invalid order ID.');
          return;
        }

        this.currentOrderId = id;
        this.fetchOrder(id, false);
      });
  }

  protected refresh(): void {
    if (!this.currentOrderId) {
      return;
    }

    this.fetchOrder(this.currentOrderId, true);
  }

  private fetchOrder(id: string, isRefresh: boolean): void {
    if (isRefresh) {
      this.refreshing.set(true);
    } else {
      this.loading.set(true);
    }

    this.errorMessage.set(null);
    this.errorStatus.set(0);

    this.orderApi.getOrderById(id).subscribe({
      next: data => {
        this.order.set(data);
        this.loading.set(false);
        this.refreshing.set(false);
        this.syncPolling(data.status);
      },
      error: (err: ParsedApiError) => {
        this.loading.set(false);
        this.refreshing.set(false);
        this.errorStatus.set(err.status);
        this.errorMessage.set(err.message);
        this.stopPolling();
      }
    });
  }

  private syncPolling(status: OrderStatus): void {
    const shouldPoll = status === OrderStatus.Pending || status === OrderStatus.Processing;

    if (shouldPoll && !this.pollTimer) {
      this.autoRefreshing.set(true);
      this.pollTimer = setInterval(() => {
        if (!this.currentOrderId || this.refreshing()) {
          return;
        }

        this.orderApi.getOrderById(this.currentOrderId).subscribe({
          next: updated => {
            this.order.set(updated);
            if (updated.status !== OrderStatus.Pending && updated.status !== OrderStatus.Processing) {
              this.stopPolling();
            }
          },
          error: () => {
            this.stopPolling();
          }
        });
      }, 2500);
    } else if (!shouldPoll) {
      this.stopPolling();
    }
  }

  private stopPolling(): void {
    if (this.pollTimer !== null) {
      clearInterval(this.pollTimer);
      this.pollTimer = null;
    }
    this.autoRefreshing.set(false);
  }
}
