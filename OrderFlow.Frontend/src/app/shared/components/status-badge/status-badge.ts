import { Component, computed, input } from '@angular/core';
import { OrderStatus, getStatusMeta } from '../../../core/models/order.model';

@Component({
  selector: 'app-status-badge',
  templateUrl: './status-badge.html',
  styleUrl: './status-badge.css'
})
export class StatusBadgeComponent {
  readonly status = input.required<OrderStatus>();
  readonly meta = computed(() => getStatusMeta(this.status()));
}
