import { Injectable, signal } from '@angular/core';

export type ToastType = 'success' | 'error' | 'info';

export interface ToastMessage {
  id: number;
  type: ToastType;
  title: string;
  message: string;
}

@Injectable({
  providedIn: 'root'
})
export class NotificationService {
  private nextId = 1;
  private readonly toastList = signal<ToastMessage[]>([]);

  readonly toasts = this.toastList.asReadonly();

  success(title: string, message: string, durationMs = 5000): void {
    this.show('success', title, message, durationMs);
  }

  error(title: string, message: string, durationMs = 7000): void {
    this.show('error', title, message, durationMs);
  }

  info(title: string, message: string, durationMs = 4500): void {
    this.show('info', title, message, durationMs);
  }

  dismiss(id: number): void {
    this.toastList.update(list => list.filter(toast => toast.id !== id));
  }

  private show(type: ToastType, title: string, message: string, durationMs: number): void {
    const id = this.nextId++;
    this.toastList.update(list => [...list, { id, type, title, message }]);

    if (durationMs > 0) {
      setTimeout(() => this.dismiss(id), durationMs);
    }
  }
}
