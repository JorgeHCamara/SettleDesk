export type UserRole = 'Forwarder' | 'Broker' | 'Shipper' | 'Analyst' | 'Operator';

export interface User {
  id: string;
  email: string;
  displayName: string;
  role: UserRole;
}

export interface LoginResponse {
  accessToken: string;
  expiresAtUtc: string;
  user: User;
}

export interface Contract {
  id: string;
  reference: string;
  commodity: string;
  quantity: number;
  unit: string;
  unitPrice: number;
  currency: string;
  totalValue: number;
  incoterm: string;
  seller: string;
  buyer: string;
  contractDate: string;
}
