import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/**
 * Client-side mirror of the server password policy (M02 §7) for instant feedback.
 * The server remains the authority (length 10, 3 of 4 classes, common-password list).
 */
export const passwordClasses: ValidatorFn = (control: AbstractControl<string>): ValidationErrors | null => {
  const value = control.value ?? '';
  if (!value) return null;
  const classes = [/[a-z]/, /[A-Z]/, /\d/, /[^A-Za-z0-9]/].filter((re) => re.test(value)).length;
  return classes >= 3 ? null : { classes: true };
};

/** Group validator: `confirm` must equal `password`. Sets the error on the confirm control so it shows in its field. */
export function passwordsMatch(passwordKey = 'password', confirmKey = 'confirm'): ValidatorFn {
  return (group: AbstractControl): ValidationErrors | null => {
    const confirm = group.get(confirmKey);
    if (!confirm) return null;
    const mismatch = !!confirm.value && group.get(passwordKey)?.value !== confirm.value;
    const { mismatch: _drop, ...rest } = confirm.errors ?? {};
    confirm.setErrors(mismatch ? { ...rest, mismatch: true } : Object.keys(rest).length ? rest : null);
    return null;
  };
}

export const NEW_PASSWORD_ERRORS: Record<string, string> = {
  required: 'Choose a password.',
  minlength: 'Use at least 10 characters.',
  classes: 'Use at least 3 of: lowercase, uppercase, digits, symbols.',
};

export const NEW_PASSWORD_HINT = 'At least 10 characters, with 3 of: lowercase, uppercase, digits, symbols.';
