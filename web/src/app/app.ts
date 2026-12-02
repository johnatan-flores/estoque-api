import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { AvisosComponent } from './core/avisos.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, AvisosComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<router-outlet /><app-avisos />`,
})
export class App {}
