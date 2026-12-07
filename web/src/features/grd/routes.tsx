import type { RouteObject } from 'react-router-dom';
import { ClassSummaryPage } from './pages/ClassSummaryPage';
import { FinalScoresPage } from './pages/FinalScoresPage';
import { GradebookPage } from './pages/GradebookPage';
import { YearResultsPage } from './pages/YearResultsPage';

export const grdRoutes: RouteObject[] = [
  { path: 'grd/gradebook', element: <GradebookPage /> },
  { path: 'grd/final-scores', element: <FinalScoresPage /> },
  { path: 'grd/class-summary', element: <ClassSummaryPage /> },
  { path: 'grd/year-results', element: <YearResultsPage /> },
];
