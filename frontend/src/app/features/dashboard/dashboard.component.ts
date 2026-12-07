import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { DashboardService } from '../../core/services/dashboard.service';
import { NotificationService } from '../../core/services/notification.service';
import { AuthService } from '../../core/auth/auth.service';
import { Dashboard } from '../../core/models/dashboard.models';
import { statusLabel } from '../../shared/task-meta';

@Component({
  selector: 'app-dashboard',
  imports: [DatePipe, RouterLink, MatCardModule, MatIconModule, MatButtonModule, MatProgressBarModule],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
})
export class DashboardComponent implements OnInit {
  private readonly dashboardService = inject(DashboardService);
  private readonly notifications = inject(NotificationService);
  protected readonly auth = inject(AuthService);

  protected readonly data = signal<Dashboard | null>(null);
  protected readonly loading = signal(true);
  protected readonly statusLabel = statusLabel;

  protected readonly openTasks = computed(() => {
    const d = this.data();
    return d ? d.totalTasks - (d.statusCounts.find((s) => s.status === 'Done')?.count ?? 0) : 0;
  });

  protected readonly completion = computed(() => {
    const d = this.data();
    if (!d || d.totalTasks === 0) return 0;
    const done = d.statusCounts.find((s) => s.status === 'Done')?.count ?? 0;
    return Math.round((done / d.totalTasks) * 100);
  });

  ngOnInit(): void {
    this.dashboardService.get().subscribe({
      next: (d) => {
        this.data.set(d);
        this.loading.set(false);
      },
      error: (err) => {
        this.notifications.error(err, 'Could not load the dashboard.');
        this.loading.set(false);
      },
    });
  }
}
