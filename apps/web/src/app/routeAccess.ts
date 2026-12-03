// Who may open a page. Every page declares one; `RequireAccess` turns it into a guard.
export type RouteAccess = 'public' | 'session' | 'subscriber' | 'business' | 'admin' | 'device'
