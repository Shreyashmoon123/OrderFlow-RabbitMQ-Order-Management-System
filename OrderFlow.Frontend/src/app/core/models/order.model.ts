export enum OrderStatus {
  Pending = 1,
  Processing = 2,
  Completed = 3,
  Failed = 4,
  Cancelled = 5
}

export interface OrderItemResponse {
  id: string;
  productName: string;
  quantity: number;
  unitPrice: number;
  lineTotal: number;
}

export interface OrderResponse {
  id: string;
  orderNumber: string;
  customerName: string;
  customerEmail: string;
  totalAmount: number;
  status: OrderStatus;
  createdAt: string;
  items: OrderItemResponse[];
}

export interface OrderItemRequest {
  productName: string;
  quantity: number;
  unitPrice: number;
}

export interface CreateOrderRequest {
  customerName: string;
  customerEmail: string;
  items: OrderItemRequest[];
}

export interface ProblemDetailsResponse {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export interface ParsedApiError {
  status: number;
  message: string;
  fieldErrors: Record<string, string[]>;
}

export interface StatusMeta {
  value: OrderStatus;
  label: string;
  cssClass: string;
  description: string;
}

export const ORDER_STATUS_META: Record<OrderStatus, StatusMeta> = {
  [OrderStatus.Pending]: {
    value: OrderStatus.Pending,
    label: 'Pending',
    cssClass: 'badge-pending',
    description: 'Order saved and queued for background processing.'
  },
  [OrderStatus.Processing]: {
    value: OrderStatus.Processing,
    label: 'Processing',
    cssClass: 'badge-processing',
    description: 'Worker service is currently processing this order.'
  },
  [OrderStatus.Completed]: {
    value: OrderStatus.Completed,
    label: 'Completed',
    cssClass: 'badge-completed',
    description: 'Order has been processed and completed successfully.'
  },
  [OrderStatus.Failed]: {
    value: OrderStatus.Failed,
    label: 'Failed',
    cssClass: 'badge-failed',
    description: 'Order processing failed after exhausting retries.'
  },
  [OrderStatus.Cancelled]: {
    value: OrderStatus.Cancelled,
    label: 'Cancelled',
    cssClass: 'badge-cancelled',
    description: 'Order was cancelled and will not be processed.'
  }
};

export const ORDER_STATUS_OPTIONS: StatusMeta[] = [
  ORDER_STATUS_META[OrderStatus.Pending],
  ORDER_STATUS_META[OrderStatus.Processing],
  ORDER_STATUS_META[OrderStatus.Completed],
  ORDER_STATUS_META[OrderStatus.Failed],
  ORDER_STATUS_META[OrderStatus.Cancelled]
];

export function normalizeOrderStatus(status: OrderStatus | string | number): OrderStatus {
  if (typeof status === 'number' && status >= 1 && status <= 5) {
    return status as OrderStatus;
  }

  if (typeof status === 'string') {
    switch (status.toLowerCase()) {
      case 'pending':
      case '1':
        return OrderStatus.Pending;
      case 'processing':
      case '2':
        return OrderStatus.Processing;
      case 'completed':
      case '3':
        return OrderStatus.Completed;
      case 'failed':
      case '4':
        return OrderStatus.Failed;
      case 'cancelled':
      case 'canceled':
      case '5':
        return OrderStatus.Cancelled;
    }
  }

  return OrderStatus.Pending;
}

export function getStatusMeta(status: OrderStatus | string | number): StatusMeta {
  return ORDER_STATUS_META[normalizeOrderStatus(status)];
}
