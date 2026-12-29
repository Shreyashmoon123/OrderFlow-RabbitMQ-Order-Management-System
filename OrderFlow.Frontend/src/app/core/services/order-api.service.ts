import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateOrderRequest,
  OrderResponse,
  ParsedApiError,
  ProblemDetailsResponse,
  normalizeOrderStatus
} from '../models/order.model';

@Injectable({
  providedIn: 'root'
})
export class OrderApiService {
  private readonly http = inject(HttpClient);
  private readonly ordersUrl = `${environment.apiBaseUrl}/orders`;

  getOrders(): Observable<OrderResponse[]> {
    return this.http.get<OrderResponse[]>(this.ordersUrl).pipe(
      map(orders => orders.map(order => this.normalizeOrder(order))),
      catchError(error => throwError(() => this.parseError(error)))
    );
  }

  getOrderById(id: string): Observable<OrderResponse> {
    return this.http.get<OrderResponse>(`${this.ordersUrl}/${encodeURIComponent(id)}`).pipe(
      map(order => this.normalizeOrder(order)),
      catchError(error => throwError(() => this.parseError(error)))
    );
  }

  createOrder(request: CreateOrderRequest): Observable<OrderResponse> {
    return this.http.post<OrderResponse>(this.ordersUrl, request).pipe(
      map(order => this.normalizeOrder(order)),
      catchError(error => throwError(() => this.parseError(error)))
    );
  }

  private normalizeOrder(order: OrderResponse): OrderResponse {
    return {
      ...order,
      status: normalizeOrderStatus(order.status),
      items: Array.isArray(order.items) ? order.items : []
    };
  }

  private parseError(error: unknown): ParsedApiError {
    if (!(error instanceof HttpErrorResponse)) {
      return {
        status: 0,
        message: 'An unexpected error occurred. Please try again.',
        fieldErrors: {}
      };
    }

    if (error.status === 0) {
      return {
        status: 0,
        message: 'Unable to reach the OrderFlow API. Verify that the backend server is running at http://localhost:5242.',
        fieldErrors: {}
      };
    }

    const problem = error.error as ProblemDetailsResponse | null;
    const fieldErrors: Record<string, string[]> = {};

    if (problem && typeof problem === 'object' && problem.errors) {
      for (const [key, messages] of Object.entries(problem.errors)) {
        if (Array.isArray(messages) && messages.length > 0) {
          fieldErrors[key] = messages;
        }
      }
    }

    let message = 'Request failed. Please review your input and try again.';

    if (problem && typeof problem === 'object') {
      if (problem.detail) {
        message = problem.detail;
      } else if (problem.title) {
        message = problem.title;
      }

      const firstFieldMessage = Object.values(fieldErrors).flat()[0];
      if (error.status === 400 && firstFieldMessage && !problem.detail) {
        message = firstFieldMessage;
      }
    } else if (error.status === 404) {
      message = 'The requested order was not found.';
    } else if (error.status >= 500) {
      message = 'A server error occurred. Please try again later.';
    }

    return {
      status: error.status,
      message,
      fieldErrors
    };
  }
}
