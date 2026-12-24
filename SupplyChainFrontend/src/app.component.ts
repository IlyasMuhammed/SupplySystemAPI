import { Component, inject } from '@angular/core';
import { RouterModule } from '@angular/router';
import { LicenceGateComponent } from './app/licence/licence-gate.component';
import { ThemeModeService } from './app/theme/theme-mode.service';
import { environment } from './environments/environment';

@Component({
    selector: 'app-root',
    standalone: true,
    imports: [RouterModule, LicenceGateComponent],
    template: `<router-outlet></router-outlet>@if (licence) {<app-licence-gate />}`
})
export class AppComponent {
    // Created once at startup so light / dark / match-my-computer applies on every route, including sign-in.
    private readonly themeMode = inject(ThemeModeService);
    readonly licence = environment.licence;
}
