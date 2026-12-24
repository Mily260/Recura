export interface AuthConfigResponse {
  allowRegistration: boolean;
  passwordResetEnabled: boolean;
}

export interface UserProfile {
  id: string;
  email: string;
  baseCurrency: string;
  timezone: string;
  locale: 'en' | 'pl';
  notifyTimeLocal: string;
  createdAt: string;
  updatedAt: string;
  isAdmin?: boolean;
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAt: string;
  refreshToken: string;
  refreshTokenExpiresAt: string;
  user: UserProfile;
}

export interface LoginRequest {
  email: string;
  password: string;
  deviceName?: string;
}

export interface RegisterRequest {
  email: string;
  password: string;
  deviceName?: string;
}

export interface UpdateProfileRequest {
  baseCurrency: string;
  timezone: string;
  locale: 'en' | 'pl';
  notifyTimeLocal: string;
}

export interface ProblemDetailsResponse {
  title?: string;
  detail?: string;
  status?: number;
  errors?: Record<string, string[]>;
}

export interface ForgotPasswordRequest {
  email: string;
}

export interface ResetPasswordRequest {
  token: string;
  newPassword: string;
}
