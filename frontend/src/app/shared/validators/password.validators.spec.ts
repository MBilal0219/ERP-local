import { FormControl, FormGroup } from '@angular/forms';
import { passwordClasses, passwordsMatch } from './password.validators';

describe('passwordClasses', () => {
  it.each([
    ['lowercaseonly', false],
    ['lower1234567', false],
    ['Lower1234567', true],
    ['lower-with-symbol1', true],
  ])('%s → valid=%s', (value, valid) => {
    expect(passwordClasses(new FormControl(value)) === null).toBe(valid);
  });
});

describe('passwordsMatch', () => {
  it('flags the confirm control on mismatch and clears it when fixed', () => {
    const group = new FormGroup(
      { password: new FormControl('Abcdefgh12!'), confirm: new FormControl('Different12!') },
      { validators: passwordsMatch() },
    );
    expect(group.controls.confirm.hasError('mismatch')).toBe(true);

    group.controls.confirm.setValue('Abcdefgh12!');
    group.updateValueAndValidity();
    expect(group.controls.confirm.hasError('mismatch')).toBe(false);
  });
});
