import { TestBed } from '@angular/core/testing';
import { AccessModule } from '../../data-access/settings.models';
import { AccessOverrides, AccessTree } from './access-tree';

const MODULES: AccessModule[] = [
  {
    code: 'SALES', name: 'Sales', pages: [{
      key: 'sales.invoices', label: 'Sales invoices', icon: 'lucideReceipt', permissions: [
        { code: 'Sales.View', action: 'View', description: 'See sales invoices', opensPage: true, alsoOn: ['Receivables'] },
        { code: 'Sales.Post', action: 'Post', description: 'Post sales invoices', opensPage: false, alsoOn: [] },
      ],
    }],
  },
];

describe('AccessTree (user mode)', () => {
  function create(fromRoles: string[], grant: string[] = [], deny: string[] = []) {
    const fixture = TestBed.createComponent(AccessTree);
    fixture.componentRef.setInput('modules', MODULES);
    fixture.componentRef.setInput('mode', 'user');
    fixture.componentRef.setInput('fromRoles', new Set(fromRoles));
    fixture.componentRef.setInput('grant', new Set(grant));
    fixture.componentRef.setInput('deny', new Set(deny));
    fixture.detectChanges();
    return fixture;
  }

  it('shows what the person gets: block beats the role, allow adds to it', () => {
    const fixture = create(['Sales.View', 'Sales.Post'], [], ['Sales.Post']);
    const result = (code: string) =>
      (fixture.nativeElement as HTMLElement).querySelector(`[data-testid="access-${code}"] td:last-child`)!.textContent!.trim();
    expect(result('Sales.View')).toBe('Allowed');
    expect(result('Sales.Post')).toBe('Not allowed');
  });

  it('moves a permission between allow, block and back to the role', () => {
    const fixture = create(['Sales.View']);
    const tree = fixture.componentInstance as unknown as { setChoice(code: string, v: string): void };
    const emitted: AccessOverrides[] = [];
    fixture.componentInstance.overridesChange.subscribe((e) => emitted.push(e));

    tree.setChoice('Sales.Post', 'allow');
    expect([...emitted[0].grant]).toEqual(['Sales.Post']);

    fixture.componentRef.setInput('grant', emitted[0].grant);
    tree.setChoice('Sales.Post', 'block');
    expect([...emitted[1].grant]).toEqual([]);
    expect([...emitted[1].deny]).toEqual(['Sales.Post']);

    fixture.componentRef.setInput('deny', emitted[1].deny);
    tree.setChoice('Sales.Post', 'role');
    expect(emitted[2].grant.size + emitted[2].deny.size).toBe(0);
  });
});
