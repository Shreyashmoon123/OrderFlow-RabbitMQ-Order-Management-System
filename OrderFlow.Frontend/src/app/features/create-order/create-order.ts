import { CurrencyPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormArray,
  FormBuilder,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators
} from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { CreateOrderRequest, ParsedApiError } from '../../core/models/order.model';
import { NotificationService } from '../../core/services/notification.service';
import { OrderApiService } from '../../core/services/order-api.service';

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

function nonWhitespaceValidator(control: AbstractControl): ValidationErrors | null {
  const value = control.value;
  if (typeof value === 'string' && value.length > 0 && value.trim().length === 0) {
    return { whitespace: true };
  }
  return null;
}

@Component({
  selector: 'app-create-order',
  imports: [ReactiveFormsModule, RouterLink, CurrencyPipe],
  templateUrl: './create-order.html',
  styleUrl: './create-order.css'
})
export class CreateOrderComponent {
  private readonly fb = inject(FormBuilder);
  private readonly orderApi = inject(OrderApiService);
  private readonly notifications = inject(NotificationService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly submitting = signal(false);
  protected readonly serverError = signal<string | null>(null);
  protected readonly serverFieldErrors = signal<string[]>([]);
  protected readonly lineTotals = signal<number[]>([0]);
  protected readonly grandTotal = signal<number>(0);

  protected readonly form: FormGroup = this.fb.group({
    customerName: ['', [Validators.required, nonWhitespaceValidator, Validators.maxLength(100)]],
    customerEmail: [
      '',
      [Validators.required, Validators.pattern(EMAIL_PATTERN), Validators.maxLength(150)]
    ],
    items: this.fb.array([this.createItemGroup()])
  });

  constructor() {
    this.form.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.recalculateTotals());

    this.recalculateTotals();
  }

  protected get itemsArray(): FormArray<FormGroup> {
    return this.form.get('items') as FormArray<FormGroup>;
  }

  protected addItem(): void {
    this.itemsArray.push(this.createItemGroup());
    this.recalculateTotals();
  }

  protected removeItem(index: number): void {
    if (this.itemsArray.length <= 1) {
      return;
    }

    this.itemsArray.removeAt(index);
    this.recalculateTotals();
  }

  protected getLineTotal(index: number): number {
    return this.lineTotals()[index] ?? 0;
  }

  protected isControlInvalid(control: AbstractControl | null): boolean {
    return !!control && control.invalid && (control.dirty || control.touched);
  }

  protected getFieldError(control: AbstractControl | null, label: string): string {
    if (!control || !control.errors) {
      return '';
    }

    if (control.errors['required'] || control.errors['whitespace']) {
      return `${label} is required.`;
    }
    if (control.errors['pattern']) {
      return label === 'Customer email'
        ? 'Enter a valid email address (e.g., name@example.com).'
        : `${label} must be a whole number greater than zero.`;
    }
    if (control.errors['min']) {
      return `${label} must be greater than zero.`;
    }
    if (control.errors['max']) {
      return `${label} exceeds the maximum supported value.`;
    }
    if (control.errors['maxlength']) {
      return `${label} cannot exceed ${control.errors['maxlength'].requiredLength} characters.`;
    }

    return `${label} is invalid.`;
  }

  protected onSubmit(): void {
    this.serverError.set(null);
    this.serverFieldErrors.set([]);

    if (this.form.invalid || this.itemsArray.length === 0) {
      this.form.markAllAsTouched();
      return;
    }

    const raw = this.form.getRawValue();
    const request: CreateOrderRequest = {
      customerName: String(raw.customerName).trim(),
      customerEmail: String(raw.customerEmail).trim(),
      items: (raw.items as Array<{ productName: string; quantity: number; unitPrice: number }>).map(
        item => ({
          productName: String(item.productName).trim(),
          quantity: Number(item.quantity),
          unitPrice: Number(item.unitPrice)
        })
      )
    };

    this.submitting.set(true);

    this.orderApi.createOrder(request).subscribe({
      next: createdOrder => {
        this.submitting.set(false);
        this.notifications.success(
          'Order created',
          `Order ${createdOrder.orderNumber} was submitted and queued for processing.`
        );
        void this.router.navigate(['/orders', createdOrder.id]);
      },
      error: (err: ParsedApiError) => {
        this.submitting.set(false);
        this.serverError.set(err.message);
        const flatErrors = Object.values(err.fieldErrors).flat();
        this.serverFieldErrors.set(flatErrors);
        this.notifications.error('Order creation failed', err.message);
      }
    });
  }

  private createItemGroup(): FormGroup {
    return this.fb.group({
      productName: ['', [Validators.required, nonWhitespaceValidator, Validators.maxLength(150)]],
      quantity: [1, [Validators.required, Validators.min(1), Validators.pattern(/^[1-9]\d*$/)]],
      unitPrice: [null, [Validators.required, Validators.min(0.01), Validators.max(9999999999999999.99)]]
    });
  }

  private recalculateTotals(): void {
    const totals = this.itemsArray.controls.map(group => {
      const qty = Number(group.get('quantity')?.value);
      const price = Number(group.get('unitPrice')?.value);
      if (!Number.isFinite(qty) || !Number.isFinite(price) || qty <= 0 || price <= 0) {
        return 0;
      }
      return Math.round(qty * price * 100) / 100;
    });

    this.lineTotals.set(totals);
    const sum = totals.reduce((acc, value) => acc + value, 0);
    this.grandTotal.set(Math.round(sum * 100) / 100);
  }
}
