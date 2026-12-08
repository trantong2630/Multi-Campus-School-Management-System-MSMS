import { LeadershipBoard } from '../components/LeadershipBoard';

/** Tình hình phân hiệu (hiệu phó): khung chung với màn Hiệu trưởng, chỉ các phân hiệu đang phụ trách, thêm việc chờ xếp lớp và tiết chờ xử lý. */
export function CampusBoardPage() {
  return <LeadershipBoard scope="campus" />;
}
