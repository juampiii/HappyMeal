import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';

export type WeekDay = 'monday' | 'tuesday' | 'wednesday' | 'thursday' | 'friday';
export type MealType = 'lunch' | 'dinner';

export interface PlannedRecipe {
  id: string;
  recipeId: string;
  name: string;
  servings: number;
  exceedsHouseholdSize: boolean;
  recipeHidden: boolean;
}
export interface PlannedMeal {
  mealType: MealType;
  plannedRecipes: PlannedRecipe[];
}
export interface PlannedDay {
  day: WeekDay;
  /** yyyy-MM-dd */
  date: string;
  meals: PlannedMeal[];
}
export interface MenuWeek {
  /** Monday, yyyy-MM-dd */
  weekStart: string;
  isPast: boolean;
  householdSize: number;
  days: PlannedDay[];
}
export interface MenuRecipe {
  id: string;
  name: string;
  servings: number | null;
}

/** Formats a date as yyyy-MM-dd from its local calendar parts. */
export function formatWeekStart(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** The Monday of the week that contains the date, as yyyy-MM-dd. */
export function mondayOf(date: Date): string {
  const monday = new Date(date.getFullYear(), date.getMonth(), date.getDate());
  monday.setDate(monday.getDate() - ((monday.getDay() + 6) % 7));
  return formatWeekStart(monday);
}

@Injectable({ providedIn: 'root' })
export class Menus {
  private http = inject(HttpClient);

  week(weekStart: string) {
    return firstValueFrom(this.http.get<MenuWeek>(`/api/menus/${weekStart}`));
  }
  recipes(name?: string) {
    const trimmed = name?.trim();
    const params = trimmed ? new HttpParams().set('name', trimmed) : undefined;
    return firstValueFrom(this.http.get<{ items: MenuRecipe[] }>('/api/menus/recipes', { params }));
  }
  add(weekStart: string, day: WeekDay, mealType: MealType, recipeId: string, servings?: number) {
    const body = servings === undefined ? { recipeId } : { recipeId, servings };
    return firstValueFrom(this.http.post<PlannedRecipe>(this.meal(weekStart, day, mealType), body));
  }
  changeServings(
    weekStart: string,
    day: WeekDay,
    mealType: MealType,
    plannedRecipeId: string,
    servings: number,
  ) {
    return firstValueFrom(
      this.http.put<PlannedRecipe>(this.planned(weekStart, day, mealType, plannedRecipeId), {
        servings,
      }),
    );
  }
  replace(
    weekStart: string,
    day: WeekDay,
    mealType: MealType,
    plannedRecipeId: string,
    recipeId: string,
  ) {
    return firstValueFrom(
      this.http.put<PlannedRecipe>(
        `${this.planned(weekStart, day, mealType, plannedRecipeId)}/recipe`,
        { recipeId },
      ),
    );
  }
  remove(weekStart: string, day: WeekDay, mealType: MealType, plannedRecipeId: string) {
    return firstValueFrom(
      this.http.delete<void>(this.planned(weekStart, day, mealType, plannedRecipeId)),
    );
  }

  private meal(weekStart: string, day: WeekDay, mealType: MealType) {
    return `/api/menus/${weekStart}/days/${day}/meals/${mealType}/recipes`;
  }
  private planned(weekStart: string, day: WeekDay, mealType: MealType, id: string) {
    return `${this.meal(weekStart, day, mealType)}/${id}`;
  }
}
