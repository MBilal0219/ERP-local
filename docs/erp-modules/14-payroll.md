# Module 14: Employees and payroll (shifts, overtime, advances, daily/weekly/monthly pay)

## Purpose
Pay workers correctly whether they are paid daily, weekly, monthly or per piece, include winter overtime,
deduct advances, and keep every employee's ledger automatic.

## Employee = party with two accounts
Creating an employee (party type EMPLOYEE) creates automatically:
- **Salary payable** account under Payables → Salaries payable (what you owe them),
- **Advance** account under Receivables → Employee advances (what they owe you).
(Or one combined account if the owner prefers "one person, one account". Two accounts make the balance
sheet clearer; choose once per tenant.)

## Employee setup
`pay_type`: DAILY | WEEKLY | MONTHLY | PIECE_RATE | MIXED; `base_rate` (per day / per week / per month);
`shift_id`; `overtime_rate` (per hour, or multiplier of hourly rate); joining date, CNIC, phone, branch,
department (turning, polishing, packing, shop).

## Shifts and attendance
```
shifts       id, tenant_id, name (Day, Night, Winter day), start_time, end_time, break_minutes,
             standard_hours, season (ALL | WINTER | SUMMER), valid_from, valid_to
attendance   id, employee_id, date, shift_id, time_in, time_out, status (PRESENT | ABSENT | LEAVE | HALF_DAY | HOLIDAY),
             worked_hours, overtime_hours (worked − standard, if > 0 and approved)
```
Winter overtime: switch the season's shift (shorter standard hours or a longer working day) and overtime
hours compute automatically; approval by supervisor before payroll.

## Piece-rate work
Production labour entries (module 09) with an employee and pieces done are pulled into that employee's
payroll at the operation rate.

## Advances
- Advance given: Dr employee advance account / Cr cash. Can be given any day.
- Recovery plan per advance: full at next pay, or fixed instalment per pay period.

## Payroll run
Pick period type (daily / weekly / monthly) and dates → system lists employees of that pay type:
earnings = days × daily rate (or monthly ÷ days in month × days present) + overtime hours × OT rate +
piece-rate amount + bonus; deductions = advance instalment + absence + other; net pay.
Review, then POST:

| Account | Dr | Cr |
|---|---|---|
| Wages / salary expense (or Production labour applied for factory workers) | gross | |
| Overtime expense | overtime | |
| Employee salary payable | | net |
| Employee advance account | | advance recovered |

Pay out: Dr employee salary payable / Cr cash or bank (salary slip printed).

## Tables
```
employees (extends parties), employee_pay_profiles, shifts, attendance, overtime_approvals,
employee_advances (amount, date, instalment, remaining computed from ledger),
payroll_runs (period_type, from, to, status, journal_entry_id),
payroll_lines (employee_id, days, hours, ot_hours, pieces, earnings json, deductions json, net)
salary_payments
```

## Build steps
1. Employee form (auto accounts), pay profile, shifts.
2. Attendance entry (daily sheet for all workers in one grid) and overtime approval.
3. Advance screen + employee ledger.
4. Payroll run, salary slip, payment.

## Done when
A daily worker with 6 days, 10 OT hours and a Rs 5,000 advance shows the right net pay, the advance balance
drops by the instalment, and wages appear in the P&L.
