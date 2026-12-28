import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountType, ChartNode, HEAD_TYPES } from '../../data-access/accounts.models';
import { HEAD_MIN_LEVEL, headRows, NATURE_LABELS, typeLabel } from '../../util/accounts.util';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
const MAX_LEVEL = 8;

/**
 * /app/accounts/chart/heads/new?parent=… and /app/accounts/chart/heads/:id — one account head. Laid out like eas-accounts'
 * Account Head form (Save / Cancel on top, Enter moves on, Enter on the last field saves) in this app's look.
 */
@Component({
  selector: 'app-head-form-page',
  imports: [ShortcutKey, PageHeader, FormSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, SelectImports,
    HlmSkeletonImports, HlmSpinnerImports, EntitySelect, FormErrorAlert, StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './head-form.html',
})
export class HeadFormPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);

  readonly id = input<string | undefined>(undefined);
  readonly parent = input<string | undefined>(undefined);

  private readonly titleInput = viewChild<ElementRef<HTMLInputElement>>('titleInput');
  private readonly urduInput = viewChild<ElementRef<HTMLInputElement>>('urduInput');

  protected readonly typeLabel = typeLabel;
  protected readonly natureLabels = NATURE_LABELS;
  protected readonly nodes = signal<ChartNode[] | null>(null);
  protected readonly isNew = computed(() => !this.id());
  protected readonly node = computed(() => this.nodes()?.find((n) => n.id === this.id()) ?? null);
  protected readonly accounts = computed(() => headRows(this.nodes() ?? []).find((r) => r.node.id === this.id()) ?? null);
  protected readonly parentId = signal<string | null>(null);
  protected readonly parentTouched = signal(false);
  protected readonly parentMissing = computed(() => this.parentTouched() && !this.parentId());
  protected readonly parentNode = computed(() => this.nodes()?.find((n) => n.id === this.parentId()) ?? null);
  protected readonly kind = signal<AccountType>('General');
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  /** Where a head can go: any active group of level 2 or deeper with room below, never under itself. */
  protected readonly parents = computed<EntityOption[]>(() => {
    const nodes = this.nodes() ?? [];
    const current = this.node();
    if (current?.isSystem) return nodes.filter((n) => n.id === current.parentId).map(option);
    return nodes
      .filter((n) => !n.isPostable && n.isActive && n.level >= HEAD_MIN_LEVEL - 1 && n.level < MAX_LEVEL - 1)
      .filter((n) => !current || (n.nature === current.nature && n.id !== current.id && !n.code.startsWith(`${current.code}-`)))
      .map(option);
  });

  /** Kinds to choose from (under a General group); null = inherited from the group above. */
  protected readonly kinds = computed<AccountType[] | null>(() => {
    const parent = this.parentNode();
    if (!parent || parent.type !== 'General' || this.node()?.isSystem) return null;
    return HEAD_TYPES[parent.nature];
  });
  protected readonly kindLocked = computed(() => !!this.node() && ((this.accounts()?.accounts ?? 0) + (this.accounts()?.groups ?? 0)) > 0);

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(150)] }),
    nameUr: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(150)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.load(id));
    });
    // Another category's list may not hold the chosen kind; General is always first.
    effect(() => {
      const kinds = this.kinds();
      untracked(() => {
        if (kinds && !kinds.includes(this.kind())) this.kind.set('General');
      });
    });
  }

  protected onTitleEnter(event: Event): void {
    event.preventDefault();
    this.urduInput()?.nativeElement.focus();
  }

  protected onUrduEnter(event: Event): void {
    event.preventDefault();
    void this.save();
  }

  protected async save(): Promise<void> {
    this.parentTouched.set(true);
    const parentId = this.parentId();
    if (this.form.invalid || !parentId) {
      this.form.markAllAsTouched();
      if (!this.form.controls.name.valid) this.titleInput()?.nativeElement.focus();
      return;
    }
    const v = this.form.getRawValue();
    const clean = (value: string) => value.trim() || null;
    const common = { name: v.name.trim(), nameUr: clean(v.nameUr), description: clean(v.description) };
    this.pending.set(true);
    this.error.set(null);
    try {
      const node = this.node();
      if (node) {
        if (parentId !== node.parentId) await firstValueFrom(this.api.moveAccount(node.id, parentId));
        const type = this.kinds() && !this.kindLocked() && this.kind() !== node.type ? this.kind() : null;
        await firstValueFrom(this.api.updateAccount(node.id, { ...common, isActive: v.isActive, isFrozen: false, type }));
      } else {
        await firstValueFrom(this.api.createAccount({ ...common, parentId, isPostable: false, type: this.kinds() ? this.kind() : null }));
      }
      toast.success(`${common.name} saved`);
      await this.back();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/accounts/chart/heads']);
  }

  private async load(id: string | undefined): Promise<void> {
    try {
      this.nodes.set(await firstValueFrom(this.api.chart()));
      const node = this.nodes()!.find((n) => n.id === id);
      this.parentId.set(node ? node.parentId : (this.parent() ?? null));
      if (node) {
        this.kind.set(node.type);
        this.form.reset({ name: node.name, nameUr: node.nameUr ?? '', description: node.description ?? '', isActive: node.isActive });
        if (node.isSystem) this.form.controls.isActive.disable();
      }
      setTimeout(() => this.titleInput()?.nativeElement.focus());
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}

const option = (n: ChartNode): EntityOption => ({ id: n.id, label: n.name, hint: `${n.code} · ${NATURE_LABELS[n.nature]}` });
