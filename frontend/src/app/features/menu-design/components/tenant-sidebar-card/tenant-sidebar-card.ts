import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { firstValueFrom } from 'rxjs';
import { problemMessage } from '../../../../core/http/problem';
import { SidebarNav } from '../../../../core/layout/app-sidebar/sidebar-nav/sidebar-nav';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { MenuDesignApi } from '../../data-access/menu-design.api';
import { MenuTemplateItem, TenantMenuSummary } from '../../data-access/menu-design.models';
import { toastError } from '../../../../core/http/error-toast.interceptor';

/**
 * Tenant page card for EAS staff (ERP module 02b step 5): the company's live sidebar, Apply template (into its draft) and
 * Edit (the designer for this company). The SIDEBAR_DESIGN switch on the Modules card decides whether the company's own
 * admins may also design it.
 */
@Component({
  selector: 'app-tenant-sidebar-card',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    RouterLink, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmSkeletonImports, HlmSpinnerImports,
    EntitySelect, FormErrorAlert, SidebarNav,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard data-testid="tenant-sidebar">
      <div hlmCardHeader>
        <h2 hlmCardTitle>Sidebar</h2>
        <p hlmCardDescription>The company sidebar its people get (a role may have its own). Apply a template, or edit it here.</p>
      </div>
      <div hlmCardContent class="flex flex-col gap-4">
        <app-form-error-alert [message]="error()" />
        @if (summary(); as s) {
          <div class="flex flex-wrap items-center gap-2 text-sm">
            <span>{{ source() }}</span>
            @if (s.company.hasDraft) { <span hlmBadge variant="secondary">Draft waiting to be published</span> }
          </div>
          <ng-scrollbar hlm orientation="vertical" class="min-w-0 bg-sidebar text-sidebar-foreground max-h-80 w-64 rounded-md border"><div class="pointer-events-none py-2" inert>
            <app-sidebar-nav [groups]="s.live" />
          </div></ng-scrollbar>
          <div class="flex flex-wrap items-end gap-2">
            <div hlmField class="w-64">
              <label hlmFieldLabel for="apply-template">Template</label>
              <app-entity-select inputId="apply-template" noun="template" placeholder="Pick a template" [options]="templateOptions()" [value]="templateId()" (valueChange)="templateId.set($event)" />
            </div>
            <button hlmBtn variant="outline" type="button" [disabled]="!templateId() || pending()" (click)="apply()">
              @if (pending()) { <hlm-spinner /> }
              Apply template
            </button>
            <a hlmBtn [routerLink]="['/platform/tenants', tenantId(), 'sidebar']">Edit sidebar</a>
          </div>
        } @else {
          <div hlmSkeleton class="h-40 w-64" aria-busy="true" aria-label="Loading sidebar"></div>
        }
      </div>
    </section>
  `,
})
export class TenantSidebarCard {
  private readonly api = inject(MenuDesignApi);
  private readonly confirm = inject(ConfirmService);

  readonly tenantId = input.required<string>();

  protected readonly summary = signal<TenantMenuSummary | null>(null);
  protected readonly templates = signal<MenuTemplateItem[]>([]);
  protected readonly templateId = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly templateOptions = computed<EntityOption[]>(() => this.templates().map((t) => ({ id: t.id, label: t.name })));
  protected readonly source = computed(() => {
    const s = this.summary();
    if (!s) return '';
    if (s.fromTemplate) return `From the template "${s.fromTemplate}"`;
    return s.company.isPublished ? 'Designed for this company' : 'The built-in sidebar';
  });

  constructor() {
    effect(() => void this.load(this.tenantId()));
  }

  protected async apply(): Promise<void> {
    const template = this.templates().find((t) => t.id === this.templateId());
    if (!template) return;
    if (this.summary()?.company.hasOwn) {
      const ok = await this.confirm.ask({
        title: `Replace this company's sidebar with "${template.name}"?`,
        description: 'The template goes into the draft and replaces what is there. People keep the live sidebar until it is published.',
        confirmLabel: 'Apply template',
      });
      if (!ok) return;
    }
    this.pending.set(true);
    try {
      await firstValueFrom(this.api.applyTemplate(this.tenantId(), template.id));
      toast.success(`"${template.name}" is in the draft. Open Edit sidebar to publish it.`);
      this.templateId.set(null);
      await this.load(this.tenantId());
    } catch (error) {
      toastError(error);
    } finally {
      this.pending.set(false);
    }
  }

  private async load(tenantId: string): Promise<void> {
    try {
      const [summary, templates] = await Promise.all([
        firstValueFrom(this.api.tenantMenu(tenantId)),
        firstValueFrom(this.api.templates()),
      ]);
      this.summary.set(summary);
      this.templates.set(templates);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
