import { Routes } from '@angular/router';
import { authGuard } from './auth/auth-guard';
import { noAccessPath, signInPath } from './auth/auth-routes';
import { NoAccessPage } from './auth/no-access-page';
import { SignInPage } from './auth/sign-in-page';
import { MenuDayPage } from './menu/menu-day-page';
import { MenuPage } from './menu/menu-page';
import { RecipeList } from './recipe-list';
import { RecipePage } from './recipe-page';
export const routes: Routes = [
  { path: signInPath, component: SignInPage },
  { path: noAccessPath, component: NoAccessPage },
  { path: '', component: RecipeList, canActivate: [authGuard] },
  { path: 'recipes/new', component: RecipePage, canActivate: [authGuard] },
  { path: 'recipes/:id', component: RecipePage, canActivate: [authGuard] },
  { path: 'menu', component: MenuPage, canActivate: [authGuard] },
  { path: 'menu/day/:day', component: MenuDayPage, canActivate: [authGuard] },
  { path: '**', redirectTo: '' },
];
