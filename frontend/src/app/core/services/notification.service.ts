import { inject, Injectable } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { apiErrorMessage } from '../http/api-error';

@Injectable({ providedIn: 'root' })
export class NotificationService {
  private readonly snackBar = inject(MatSnackBar);

  success(message: string): void {
    this.snackBar.open(message, undefined, { duration: 2500 });
  }

  error(error: unknown, fallback?: string): void {
    this.snackBar.open(apiErrorMessage(error, fallback), 'Dismiss', { duration: 6000, panelClass: 'snack-error' });
  }
}
