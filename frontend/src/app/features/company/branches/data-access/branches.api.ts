import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export interface Branch {
  id: string;
  code: string;
  name: string;
  address: string | null;
  city: string | null;
  phone: string | null;
  isHeadOffice: boolean;
  isActive: boolean;
  users: number;
}

export type SaveBranch = Omit<Branch, 'id' | 'isHeadOffice' | 'users'>;

export interface UserBranches {
  /** Owner or holder of Branches.ViewAll: every branch, whatever is ticked. */
  allBranches: boolean;
  branchIds: string[];
  defaultBranchId: string | null;
}

/** /api/branches and the branches of a user (ERP module 02 §3). */
@Injectable({ providedIn: 'root' })
export class BranchesApi {
  private readonly http = inject(HttpClient);

  branches(): Observable<Branch[]> {
    return this.http.get<Branch[]>('/api/branches');
  }

  branch(id: string): Observable<Branch> {
    return this.http.get<Branch>(`/api/branches/${id}`);
  }

  create(body: SaveBranch): Observable<Branch> {
    return this.http.post<Branch>('/api/branches', body);
  }

  update(id: string, body: SaveBranch): Observable<Branch> {
    return this.http.put<Branch>(`/api/branches/${id}`, body);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`/api/branches/${id}`);
  }

  userBranches(userId: string): Observable<UserBranches> {
    return this.http.get<UserBranches>(`/api/users/${userId}/branches`);
  }

  setUserBranches(userId: string, branchIds: string[], defaultBranchId: string | null): Observable<UserBranches> {
    return this.http.put<UserBranches>(`/api/users/${userId}/branches`, { branchIds, defaultBranchId });
  }
}
