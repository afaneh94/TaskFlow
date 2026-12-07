import { Component, inject, OnDestroy, OnInit } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { AuthService } from '../core/auth/auth.service';
import { RealtimeService } from '../core/realtime/realtime.service';
import { NotificationBellComponent } from './notification-bell.component';
import { initials } from '../shared/task-meta';

@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet, RouterLink, RouterLinkActive, MatToolbarModule, MatButtonModule, MatIconModule, MatMenuModule,
    NotificationBellComponent,
  ],
  template: `
    <mat-toolbar class="toolbar">
      <a routerLink="/dashboard" class="brand">
        <mat-icon>view_kanban</mat-icon>
        <span>TaskFlow</span>
      </a>
      <nav class="nav">
        <a mat-button routerLink="/dashboard" routerLinkActive="active">Dashboard</a>
        <a mat-button routerLink="/projects" routerLinkActive="active">Projects</a>
      </nav>
      <span class="spacer"></span>
      @if (auth.currentUser(); as user) {
        <app-notification-bell />
        <button mat-button [matMenuTriggerFor]="userMenu" class="user-button">
          <span class="avatar">{{ initials(user.displayName) }}</span>
          <span class="user-name">{{ user.displayName }}</span>
        </button>
        <mat-menu #userMenu="matMenu" xPosition="before">
          <div class="menu-email">{{ user.email }}</div>
          <button mat-menu-item (click)="auth.logout()">
            <mat-icon>logout</mat-icon>
            <span>Sign out</span>
          </button>
        </mat-menu>
      }
    </mat-toolbar>
    <main class="content">
      <router-outlet />
    </main>
  `,
  styles: `
    .toolbar { position: sticky; top: 0; z-index: 10; gap: 16px; background: var(--tf-surface); border-bottom: 1px solid var(--tf-border); }
    .brand { display: flex; align-items: center; gap: 8px; font-weight: 600; color: var(--tf-primary); text-decoration: none; }
    .nav a.active { background: var(--tf-primary-soft); }
    .spacer { flex: 1; }
    .user-button { display: flex; align-items: center; }
    .avatar { display: inline-grid; place-items: center; width: 30px; height: 30px; border-radius: 50%; margin-right: 8px;
      background: var(--tf-primary); color: #fff; font-size: 12px; font-weight: 600; }
    .menu-email { padding: 8px 16px; color: var(--tf-muted); font-size: 13px; }
    .content { padding: 24px; max-width: 1400px; margin: 0 auto; }
    @media (max-width: 640px) { .user-name { display: none; } .content { padding: 12px; } }
  `,
})
export class ShellComponent implements OnInit, OnDestroy {
  protected readonly auth = inject(AuthService);
  protected readonly initials = initials;
  private readonly realtime = inject(RealtimeService);

  // The shell only exists while signed in, so it owns the lifetime of the live connection.
  ngOnInit(): void {
    void this.realtime.start();
  }

  ngOnDestroy(): void {
    void this.realtime.stop();
  }
}
