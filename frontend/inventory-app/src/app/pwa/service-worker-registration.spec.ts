import { TestBed } from '@angular/core/testing';
import { SwRegistrationOptions, SwUpdate } from '@angular/service-worker';
import {
  SERVICE_WORKER_REGISTRATION_STRATEGY,
  provideRestockrooServiceWorker
} from './service-worker-registration';

describe('provideRestockrooServiceWorker (issue #1388)', () => {
  it('does not register the worker in dev mode', () => {
    TestBed.configureTestingModule({ providers: [provideRestockrooServiceWorker(true)] });
    expect(TestBed.inject(SwRegistrationOptions).enabled).toBe(false);
    // SwUpdate is still injectable, but disabled, so nothing listens for versions.
    expect(TestBed.inject(SwUpdate).isEnabled).toBe(false);
  });

  it('registers the worker outside dev mode, once the app is stable or after 30 seconds', () => {
    TestBed.configureTestingModule({ providers: [provideRestockrooServiceWorker(false)] });
    const options = TestBed.inject(SwRegistrationOptions);
    expect(options.enabled).toBe(true);
    expect(options.registrationStrategy).toBe('registerWhenStable:30000');
    expect(SERVICE_WORKER_REGISTRATION_STRATEGY).toBe('registerWhenStable:30000');
  });

  it('follows the running mode by default, which is dev mode under Jest', () => {
    TestBed.configureTestingModule({ providers: [provideRestockrooServiceWorker()] });
    expect(TestBed.inject(SwRegistrationOptions).enabled).toBe(false);
  });
});
