import { Navigate, createBrowserRouter } from 'react-router-dom';
import { admRoutes } from '@/features/adm/routes';
import { attRoutes } from '@/features/att/routes';
import { grdRoutes } from '@/features/grd/routes';
import { iamRoutes } from '@/features/iam/routes';
import { pplRoutes } from '@/features/ppl/routes';
import { schRoutes } from '@/features/sch/routes';
import { scdRoutes } from '@/features/scd/routes';
import { parRoutes } from '@/features/par/routes';
import { lrnRoutes } from '@/features/lrn/routes';
import { comRoutes } from '@/features/com/routes';
import { ForgotPasswordPage } from '@/features/iam/pages/ForgotPasswordPage';
import { LoginPage } from '@/features/iam/pages/LoginPage';
import { AppLayout } from './AppLayout';
import { RequireAuth } from './RequireAuth';

// Mỗi feature export routes của mình; file này chỉ ghép lại.
export const router = createBrowserRouter([
  { path: '/login', element: <LoginPage /> },
  { path: '/forgot-password', element: <ForgotPasswordPage /> },
  {
    element: <RequireAuth />,
    children: [
      {
        path: '/',
        element: <AppLayout />,
        children: [...admRoutes, ...iamRoutes, ...schRoutes, ...pplRoutes, ...scdRoutes, ...grdRoutes, ...attRoutes, ...lrnRoutes, ...parRoutes, ...comRoutes],
      },
    ],
  },
  { path: '*', element: <Navigate to="/" replace /> },
]);
