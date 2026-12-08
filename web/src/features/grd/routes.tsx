import type { RouteObject } from 'react-router-dom';
import { AcademicResultsPage } from './pages/AcademicResultsPage';
import { ConductPage } from './pages/ConductPage';
import { GradebookPage } from './pages/GradebookPage';
import { GradeWindowPage } from './pages/GradeWindowPage';
import { PupilResultsPage } from './pages/PupilResultsPage';
import { YearReviewPage } from './pages/YearReviewPage';

export const grdRoutes: RouteObject[] = [
  { path: 'grd/grade-windows', element: <GradeWindowPage /> },
  { path: 'grd/gradebook', element: <GradebookPage /> },
  { path: 'grd/conduct', element: <ConductPage /> },
  { path: 'grd/results', element: <AcademicResultsPage /> },
  { path: 'grd/year-review', element: <YearReviewPage /> },
  { path: 'grd/my-results', element: <PupilResultsPage /> },
];
