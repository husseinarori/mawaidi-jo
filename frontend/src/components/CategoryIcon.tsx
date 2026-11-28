import React from "react";
import {
  Stethoscope,
  FlaskConical,
  Scissors,
  Sparkles,
  Wrench,
  GraduationCap,
  Calendar,
} from "lucide-react";

export const CategoryIcon: React.FC<{ icon: string; className?: string }> = ({
  icon,
  className = "w-5 h-5",
}) => {
  switch (icon) {
    case "stethoscope":
      return <Stethoscope className={className} />;
    case "flask-conical":
      return <FlaskConical className={className} />;
    case "scissors":
      return <Scissors className={className} />;
    case "sparkles":
      return <Sparkles className={className} />;
    case "wrench":
      return <Wrench className={className} />;
    case "graduation-cap":
      return <GraduationCap className={className} />;
    default:
      return <Calendar className={className} />;
  }
};
