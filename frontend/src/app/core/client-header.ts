import { HttpInterceptorFn } from '@angular/common/http';

/**
 * Every state-changing request says it came from this screen. The API refuses a mutation without the header,
 * because a page on another origin cannot add one to a form post - which is the second lock behind the
 * session cookie's SameSite setting.
 */
export const clientHeader: HttpInterceptorFn = (request, next) => {
  const mutating = ['POST', 'PUT', 'PATCH', 'DELETE'].includes(request.method.toUpperCase());
  return next(
    mutating ? request.clone({ setHeaders: { 'X-Sanf-Client': 'web' } }) : request,
  );
};
